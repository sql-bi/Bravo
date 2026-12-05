using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Bravo.Core.Settings;
using Bravo.Platform.Windows.Network;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Network;

/// <summary>
/// No test reads or sets <see cref="HttpClient.DefaultProxy"/>, which comes from the settings of the machine
/// that runs the test. Where the application would use it, a test passes a <see cref="WebProxy"/> of its own.
/// </summary>
public sealed class ApplicationProxyTests
{
    private static readonly Uri s_proxyAddress = new("http://proxy.bravo.test:8080/");
    private static readonly Uri s_systemProxyAddress = new("http://system.bravo.test:3128/");

    private readonly NetworkCredential _credentials = new("test-user", "test-password");

    // The handler gets no proxy object, so it uses the system proxy that .NET creates. Only that object fails
    // over to the next proxy when a proxy auto-configuration (PAC) script returns several.
    [Fact]
    public void CreateHandler_SystemProxy_UsesTheDefaultProxyWithTheCredentials()
    {
        var proxy = ApplicationProxy.Create(new ProxySettings { Type = ProxyType.System });

        using var handler = proxy.CreateHandler(_credentials);

        var socketsHandler = GetSocketsHandler(handler);
        Assert.True(socketsHandler.UseProxy);
        Assert.Null(socketsHandler.Proxy);
        Assert.Same(_credentials, socketsHandler.DefaultProxyCredentials);
    }

    [Theory]
    [InlineData(ProxyType.None, "proxy.bravo.test:8080")]
    [InlineData(ProxyType.Custom, null)]
    [InlineData(ProxyType.Custom, "  ")]
    public void CreateHandler_NoProxyOrCustomProxyWithoutAnAddress_UsesNoProxy(ProxyType type, string? address)
    {
        var proxy = ApplicationProxy.Create(new ProxySettings { Type = type, Address = address });

        using var handler = proxy.CreateHandler(_credentials);

        Assert.False(GetSocketsHandler(handler).UseProxy);
    }

    [Fact]
    public void CreateHandler_CustomProxy_UsesTheAddressAndTheBypassSettings()
    {
        var settings = new ProxySettings
        {
            Type = ProxyType.Custom,
            Address = "proxy.bravo.test:8080",
            BypassOnLocal = true,
            BypassList = @".*\.contoso\.test; 10\..*",
        };
        var proxy = ApplicationProxy.Create(settings);

        using var handler = proxy.CreateHandler(_credentials);

        var webProxy = Assert.IsType<WebProxy>(GetSocketsHandler(handler).Proxy);
        Assert.Equal((s_proxyAddress, true), (webProxy.Address, webProxy.BypassProxyOnLocal));
        Assert.Equal([@".*\.contoso\.test", @"10\..*"], webProxy.BypassList);
    }

    // .NET doesn't authenticate with the user name and the password in the address of a proxy, and it puts
    // the address in the message of an exception that the application logs.
    [Fact]
    public void Create_CustomProxyAddressWithAUserNameAndAPassword_RemovesThemFromTheAddress()
    {
        var settings = new ProxySettings
        {
            Type = ProxyType.Custom,
            Address = "http://proxy-user:proxy-password@proxy.bravo.test:8080",
        };
        var proxy = ApplicationProxy.Create(settings);

        using var handler = proxy.CreateHandler(_credentials);
        var handlerProxy = Assert.IsType<WebProxy>(GetSocketsHandler(handler).Proxy);
        var defaultProxy = Assert.IsType<WebProxy>(proxy.CreateDefaultProxy(() => new WebProxy(), _credentials));

        // Uri equality ignores the user name and the password, so the test compares the text.
        Assert.Equal(s_proxyAddress.AbsoluteUri, handlerProxy.Address?.AbsoluteUri);
        Assert.Equal(s_proxyAddress.AbsoluteUri, defaultProxy.Address?.AbsoluteUri);
    }

    // The same DefaultProxyCredentials serve the system proxy and a custom proxy.
    [Fact]
    public void CreateHandler_CustomProxy_SetsTheCredentialsOnTheHandlerAndNotOnTheProxy()
    {
        var settings = new ProxySettings { Type = ProxyType.Custom, Address = "proxy.bravo.test:8080" };
        var proxy = ApplicationProxy.Create(settings);

        using var handler = proxy.CreateHandler(_credentials);

        var socketsHandler = GetSocketsHandler(handler);
        Assert.Null(socketsHandler.Proxy?.Credentials);
        Assert.Same(_credentials, socketsHandler.DefaultProxyCredentials);
    }

    // The trace ID of the activity that sends a request stays in the application's log. It isn't sent to the
    // server or to a proxy on the way.
    [Fact]
    public async Task CreateHandler_RequestSentWhileAnActivityIsCurrent_HasNoTraceparentHeader()
    {
        await using var server = new TestProxy();
        var proxy = ApplicationProxy.Create(new ProxySettings { Type = ProxyType.None });
        using var client = new HttpClient(proxy.CreateHandler(_credentials));
        using var activity = new Activity("Bravo.Tests").Start();

        using var response = await client.GetAsync(server.Address, TestContext.Current.CancellationToken);

        Assert.Null(Assert.Single(server.Requests).TraceParent);
    }

    [Fact]
    public void CreateDefaultProxy_NoProxy_BypassesEveryDestination()
    {
        var proxy = ApplicationProxy.Create(new ProxySettings { Type = ProxyType.None });

        var defaultProxy = proxy.CreateDefaultProxy(() => new WebProxy(s_systemProxyAddress), _credentials);

        Assert.True(defaultProxy.IsBypassed(new Uri("https://server.bravo.test/")));
    }

    // The process keeps the system proxy object that .NET created, for the same reason as the handler.
    [Fact]
    public void CreateDefaultProxy_SystemProxy_ReturnsTheSameProxyWithTheCredentials()
    {
        var proxy = ApplicationProxy.Create(new ProxySettings { Type = ProxyType.System });
        var systemProxy = new WebProxy(s_systemProxyAddress);

        var defaultProxy = proxy.CreateDefaultProxy(() => systemProxy, _credentials);

        Assert.Same(systemProxy, defaultProxy);
        Assert.Same(_credentials, defaultProxy.Credentials);
    }

    // A proxy that an environment variable specifies with a user name and a password already has credentials,
    // which answer only for that proxy. Another variable can specify a second proxy without them.
    [Fact]
    public void CreateDefaultProxy_SystemProxyThatHasCredentials_UsesThemAndThenTheApplicationCredentials()
    {
        var proxy = ApplicationProxy.Create(new ProxySettings { Type = ProxyType.System });
        var environmentCredentials = new NetworkCredential("environment-user", "environment-password");
        var systemProxy = new WebProxy(s_systemProxyAddress)
        {
            Credentials = new CredentialCache { { s_systemProxyAddress, "Basic", environmentCredentials } },
        };

        var defaultProxy = proxy.CreateDefaultProxy(() => systemProxy, _credentials);

        Assert.Same(systemProxy, defaultProxy);
        Assert.Same(environmentCredentials, defaultProxy.Credentials?.GetCredential(s_systemProxyAddress, "Basic"));
        Assert.Same(_credentials, defaultProxy.Credentials?.GetCredential(s_proxyAddress, "Basic"));
    }

    [Fact]
    public void CreateDefaultProxy_CustomProxy_HasTheAddressTheBypassSettingsAndTheCredentials()
    {
        var settings = new ProxySettings
        {
            Type = ProxyType.Custom,
            Address = "proxy.bravo.test:8080",
            BypassOnLocal = true,
            BypassList = @".*\.contoso\.test",
        };
        var proxy = ApplicationProxy.Create(settings);

        var defaultProxy = Assert.IsType<WebProxy>(proxy.CreateDefaultProxy(() => new WebProxy(), _credentials));

        Assert.Equal(
            (s_proxyAddress, true, _credentials),
            (defaultProxy.Address, defaultProxy.BypassProxyOnLocal, defaultProxy.Credentials));
        Assert.Equal([@".*\.contoso\.test"], defaultProxy.BypassList);
    }

    [Theory]
    [InlineData(ProxyType.System, true)]
    [InlineData(ProxyType.None, false)]
    [InlineData(ProxyType.Custom, false)]
    public void IsSystemProxy_OnlyForTheSystemProxyType_IsTrue(ProxyType type, bool expected)
    {
        var proxy = ApplicationProxy.Create(new ProxySettings { Type = type, Address = "proxy.bravo.test:8080" });

        Assert.Equal(expected, proxy.IsSystemProxy);
    }

    [Theory]
    [InlineData("https://ingestion.bravo.test/", "http://proxy.bravo.test:8080/")]
    [InlineData("https://ingestion.contoso.test/", null)]
    [InlineData("http://localhost:8097/", null)]
    public void GetProxy_CustomProxy_ReturnsItsAddressUnlessTheDestinationIsBypassed(string destination, string? expected)
    {
        var settings = new ProxySettings
        {
            Type = ProxyType.Custom,
            Address = "proxy.bravo.test:8080",
            BypassOnLocal = true,
            BypassList = @".*\.contoso\.test",
        };
        var proxy = ApplicationProxy.Create(settings);

        var proxyUri = proxy.GetProxy(new Uri(destination), new WebProxy(s_systemProxyAddress));

        Assert.Equal(expected, proxyUri?.ToString());
    }

    [Fact]
    public void GetProxy_SystemProxy_ReturnsWhatTheDefaultProxyReturns()
    {
        var proxy = ApplicationProxy.Create(new ProxySettings { Type = ProxyType.System });
        var systemProxy = new WebProxy(s_systemProxyAddress, BypassOnLocal: false, [@".*\.contoso\.test"]);

        Assert.Equal(s_systemProxyAddress, proxy.GetProxy(new Uri("https://ingestion.bravo.test/"), systemProxy));
        Assert.Null(proxy.GetProxy(new Uri("https://ingestion.contoso.test/"), systemProxy));
    }

    // A proxy that an environment variable specifies can have a user name and a password in its address.
    [Fact]
    public void GetProxy_SystemProxyAddressWithAUserNameAndAPassword_ReturnsTheAddressWithoutThem()
    {
        var proxy = ApplicationProxy.Create(new ProxySettings { Type = ProxyType.System });
        var systemProxy = new WebProxy("http://environment-user:environment-password@system.bravo.test:3128/");

        var proxyUri = proxy.GetProxy(new Uri("https://ingestion.bravo.test/"), systemProxy);

        Assert.Equal(s_systemProxyAddress.AbsoluteUri, proxyUri?.AbsoluteUri);
    }

    [Fact]
    public void GetProxy_NoProxy_ReturnsNull()
    {
        var proxy = ApplicationProxy.Create(new ProxySettings { Type = ProxyType.None });

        Assert.Null(proxy.GetProxy(new Uri("https://ingestion.bravo.test/"), new WebProxy(s_systemProxyAddress)));
    }

    // The handler that the application creates wraps the SocketsHttpHandler that has the proxy settings.
    private static SocketsHttpHandler GetSocketsHandler(NetworkFailureHandler handler)
    {
        return Assert.IsType<SocketsHttpHandler>(handler.InnerHandler);
    }
}
