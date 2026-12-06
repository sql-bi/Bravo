using System;
using System.Net;
using Bravo.Core.Settings;
using Bravo.Desktop.WebView;
using Bravo.Platform.Windows.Network;
using Xunit;

namespace Bravo.Desktop.Tests.WebView;

/// <summary>
/// No test reads the machine's proxy settings. A custom proxy and no proxy are resolved without them, and
/// the system proxy is never asked for a proxy server.
/// </summary>
public sealed class WebViewProxyTests
{
    private const string ProxyAddress = "proxy.bravo.test:8080";

    private static readonly Uri s_ingestion = new("https://ingestion.bravo.test/");
    private static readonly Uri s_proxy = new("http://proxy.bravo.test:8080/");

    private readonly NetworkCredential _credentials = new("test-user", "test-password");

    [Fact]
    public void AdditionalBrowserArguments_CustomProxy_SpecifyTheProxyServer()
    {
        var proxy = new WebViewProxy(CreateCustomProxy(), _credentials, s_ingestion);

        Assert.Equal("--proxy-server=http://proxy.bravo.test:8080", proxy.AdditionalBrowserArguments);
    }

    // Chromium bypass rules aren't regular expressions, and the bypass entries in the user settings are.
    [Fact]
    public void AdditionalBrowserArguments_CustomProxyBypassedForTheRemoteAddress_SpecifyNoProxy()
    {
        var proxy = new WebViewProxy(CreateCustomProxy(bypassList: @".*\.bravo\.test"), _credentials, s_ingestion);

        Assert.Equal("--no-proxy-server", proxy.AdditionalBrowserArguments);
    }

    [Fact]
    public void AdditionalBrowserArguments_NoProxy_SpecifyNoProxy()
    {
        var applicationProxy = ApplicationProxy.Create(new ProxySettings { Type = ProxyType.None });

        var proxy = new WebViewProxy(applicationProxy, _credentials, s_ingestion);

        Assert.Equal("--no-proxy-server", proxy.AdditionalBrowserArguments);
    }

    // WebView2 follows the Windows proxy settings by itself, and a web UI that calls no remote server needs no
    // proxy.
    [Fact]
    public void AdditionalBrowserArguments_SystemProxyOrNoRemoteAddress_AreNull()
    {
        var systemProxy = ApplicationProxy.Create(new ProxySettings { Type = ProxyType.System });

        Assert.Null(new WebViewProxy(systemProxy, _credentials, s_ingestion).AdditionalBrowserArguments);
        Assert.Null(new WebViewProxy(CreateCustomProxy(), _credentials, remoteAddress: null).AdditionalBrowserArguments);
    }

    // GetCredential requests the credentials for the proxy address and the Basic scheme. For that scheme,
    // ProxyCredentials returns the credentials that the user stored and nothing else.
    [Theory]
    [InlineData("http://proxy.bravo.test:8080/")]
    [InlineData("http://PROXY.bravo.test:8080")]
    public void GetCredential_ProxyForTheRemoteAddress_ReturnsTheBasicCredentials(string server)
    {
        var cache = new CredentialCache { { s_proxy, "Basic", _credentials } };
        var proxy = new WebViewProxy(CreateCustomProxy(), cache, s_ingestion);

        Assert.Same(_credentials, proxy.GetCredential(new Uri(server)));
    }

    [Theory]
    [InlineData("http://proxy.bravo.test:3128/")]
    [InlineData("https://proxy.bravo.test:8080/")]
    [InlineData("https://ingestion.bravo.test/")]
    [InlineData("http://other.bravo.test:8080/")]
    public void GetCredential_AnyOtherServer_ReturnsNull(string server)
    {
        var proxy = new WebViewProxy(CreateCustomProxy(), _credentials, s_ingestion);

        Assert.Null(proxy.GetCredential(new Uri(server)));
    }

    [Fact]
    public void GetCredential_RemoteAddressReachedWithoutAProxy_ReturnsNull()
    {
        var proxy = new WebViewProxy(CreateCustomProxy(bypassList: @".*\.bravo\.test"), _credentials, s_ingestion);

        Assert.Null(proxy.GetCredential(s_proxy));
        Assert.Null(new WebViewProxy(CreateCustomProxy(), _credentials, remoteAddress: null).GetCredential(s_proxy));
    }

    private static ApplicationProxy CreateCustomProxy(string? bypassList = null)
    {
        return ApplicationProxy.Create(new ProxySettings { Type = ProxyType.Custom, Address = ProxyAddress, BypassList = bypassList });
    }
}
