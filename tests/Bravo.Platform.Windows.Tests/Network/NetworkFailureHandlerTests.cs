using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Network;
using Bravo.Core.Settings;
using Bravo.Platform.Windows.Network;
using NSubstitute;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Network;

/// <summary>
/// The requests go to a test proxy or a test server on the loopback address. No request leaves the machine,
/// and no DNS query is sent.
/// </summary>
public sealed class NetworkFailureHandlerTests
{
    private static readonly Uri s_httpDestination = new("http://service.bravo.test/models");
    private static readonly Uri s_httpsDestination = new("https://service.bravo.test/models");

    private readonly NetworkCredential _credentials = new("test-user", "test-password");

    [Fact]
    public async Task SendAsync_ThroughAProxy_ReturnsTheResponse()
    {
        await using var proxy = new TestProxy();
        using var client = CreateClient(proxy.Address, _credentials);

        var body = await client.GetStringAsync(s_httpDestination, TestContext.Current.CancellationToken);

        Assert.Equal(proxy.Body, body);
        Assert.Equal([new TestProxyRequest("GET", s_httpDestination.AbsoluteUri, null)], proxy.Requests);
    }

    [Fact]
    public async Task SendAsync_ProxyRejectsTheCredentials_ThrowsProxyAuthenticationRequired()
    {
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""], Accepts = _credentials };
        using var client = CreateClient(proxy.Address, new NetworkCredential("test-user", "another-password"));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => client.GetAsync(s_httpDestination, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ProxyAuthenticationRequired, exception.Code);
    }

    // A client that sends synchronously gets the same error.
    [Fact]
    public async Task Send_ProxyRequiresAuthentication_ThrowsProxyAuthenticationRequired()
    {
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""] };
        using var client = CreateClient(proxy.Address, CreateDefaultProxyCredentials());
        using var request = new HttpRequestMessage(HttpMethod.Get, s_httpDestination);

        var exception = Assert.Throws<BravoException>(() => client.Send(request, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ProxyAuthenticationRequired, exception.Code);
    }

    [Fact]
    public async Task SendAsync_ProxyRequiresAuthenticationForATunnel_ThrowsProxyAuthenticationRequired()
    {
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""] };
        using var client = CreateClient(proxy.Address, CreateDefaultProxyCredentials());

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => client.GetAsync(s_httpsDestination, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ProxyAuthenticationRequired, exception.Code);
        Assert.IsType<HttpRequestException>(exception.InnerException);
    }

    [Fact]
    public async Task SendAsync_ProxyAcceptsTheCredentials_ReturnsTheResponseToTheSecondRequest()
    {
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""], Accepts = _credentials };
        using var client = CreateClient(proxy.Address, _credentials);

        var body = await client.GetStringAsync(s_httpDestination, TestContext.Current.CancellationToken);

        Assert.Equal(proxy.Body, body);
        Assert.Equal([null, "Basic"], proxy.Requests.Select(request => request.AuthorizationScheme));
    }

    // The application never sends a password that the user didn't store. A proxy that requests Basic
    // authentication gets no credentials when the application has only the current Windows user's.
    [Fact]
    public async Task SendAsync_BasicChallengeAndDefaultCredentials_SendsNoCredentials()
    {
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""] };
        using var client = CreateClient(proxy.Address, CreateDefaultProxyCredentials());

        await Assert.ThrowsAsync<BravoException>(() => client.GetAsync(s_httpDestination, TestContext.Current.CancellationToken));

        Assert.Equal([null], proxy.Requests.Select(request => request.AuthorizationScheme));
    }

    // The test proxy receives only the first message of the Negotiate exchange, which contains no secret.
    [Fact]
    public async Task SendAsync_NegotiateChallengeAndDefaultCredentials_AuthenticatesAsTheCurrentWindowsUser()
    {
        await using var proxy = new TestProxy { Challenges = ["Negotiate", "NTLM"] };
        using var client = CreateClient(proxy.Address, CreateDefaultProxyCredentials());

        await Assert.ThrowsAsync<BravoException>(() => client.GetAsync(s_httpDestination, TestContext.Current.CancellationToken));

        Assert.Equal([null, "Negotiate"], proxy.Requests.Select(request => request.AuthorizationScheme));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task SendAsync_ProxyRefusesTheTunnel_ThrowsProxyConnectionRefused(HttpStatusCode status)
    {
        await using var proxy = new TestProxy { TunnelStatus = status };
        using var client = CreateClient(proxy.Address, _credentials);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => client.GetAsync(s_httpsDestination, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ProxyConnectionRefused, exception.Code);
    }

    // .NET puts the proxy address in the message of the exception, and the application logs the exception.
    [Fact]
    public async Task SendAsync_ProxyAddressWithAPasswordRefusesTheTunnel_ThrowsAnExceptionWithoutThePassword()
    {
        await using var proxy = new TestProxy { TunnelStatus = HttpStatusCode.Forbidden };
        var address = new UriBuilder(proxy.Address) { UserName = "proxy-user", Password = "proxy-password" }.Uri;
        using var client = CreateClient(address, _credentials);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => client.GetAsync(s_httpsDestination, TestContext.Current.CancellationToken));

        var text = exception.ToString();
        Assert.Contains(proxy.Address.Authority, text, StringComparison.Ordinal);
        Assert.DoesNotContain("proxy-user", text, StringComparison.Ordinal);
        Assert.DoesNotContain("proxy-password", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendAsync_ProxyIsUnreachable_ThrowsServerUnreachable()
    {
        using var client = CreateClient(TestProxy.UnreachableAddress, _credentials);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => client.GetAsync(s_httpDestination, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServerUnreachable, exception.Code);
    }

    // .NET reports every TLS failure, including an untrusted certificate, as SecureConnectionError.
    [Fact]
    public async Task SendAsync_ServerDoesNotSpeakTls_ThrowsSecureConnectionFailed()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var responding = RespondWithoutTlsAsync(listener, TestContext.Current.CancellationToken);
        var address = new Uri($"https://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/");
        using var client = CreateClient(proxyAddress: null, _credentials);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => client.GetAsync(address, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.SecureConnectionFailed, exception.Code);
        await responding;
    }

    [Fact]
    public async Task SendAsync_NonSuccessStatusCode_ReturnsTheResponse()
    {
        using var client = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));

        using var response = await client.GetAsync(s_httpDestination, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task SendAsync_OtherRequestError_RethrowsTheSameException()
    {
        var failure = new HttpRequestException(HttpRequestError.ResponseEnded);
        using var client = CreateClient((_, _) => throw failure);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GetAsync(s_httpDestination, TestContext.Current.CancellationToken));

        Assert.Same(failure, exception);
    }

    // When .NET follows a redirect, it changes the request's URI to the one that it sends the request to next.
    [Fact]
    public async Task SendAsync_RequestFailsAfterARedirect_NamesTheServerOfTheRedirect()
    {
        using var client = CreateClient((request, _) =>
        {
            request.RequestUri = new Uri("https://redirected.bravo.test/models");
            throw new HttpRequestException(HttpRequestError.NameResolutionError);
        });

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => client.GetAsync(s_httpDestination, TestContext.Current.CancellationToken));

        Assert.Equal("The server redirected.bravo.test can't be reached.", exception.Message);
    }

    // The web UI cancels an operation by aborting its request, so a cancellation isn't a failure.
    [Fact]
    public async Task SendAsync_CallerCancelsTheRequest_ThrowsOperationCanceledException()
    {
        using var client = CreateClient(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("The delay ends only when it's canceled.");
        });
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync(s_httpDestination, cancellation.Token));
    }

    // Creates a client with the handler that the application creates for a custom proxy at the specified
    // address, or for no proxy if the address is null.
    private static HttpClient CreateClient(Uri? proxyAddress, ICredentials credentials)
    {
        var settings = proxyAddress is null
            ? new ProxySettings { Type = ProxyType.None }
            : new ProxySettings { Type = ProxyType.Custom, Address = proxyAddress.AbsoluteUri, BypassOnLocal = false };

        return new HttpClient(ApplicationProxy.Create(settings).CreateHandler(credentials));
    }

    private static HttpClient CreateClient(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> sendAsync)
    {
        return new HttpClient(new NetworkFailureHandler { InnerHandler = new StubHandler(sendAsync) });
    }

    // Creates the credentials that the application offers to a proxy when the user stored none.
    private static ProxyCredentials CreateDefaultProxyCredentials()
    {
        var settings = Substitute.For<IUserSettingsStore>();
        settings.Current.Returns(UserSettings.Default);

        return new ProxyCredentials(settings, Substitute.For<IProxyCredentialStore>());
    }

    private static async Task RespondWithoutTlsAsync(TcpListener listener, CancellationToken cancellationToken)
    {
        using var client = await listener.AcceptTcpClientAsync(cancellationToken);
        var response = Encoding.ASCII.GetBytes("HTTP/1.1 400 Bad Request\r\nConnection: close\r\n\r\n");
        await client.GetStream().WriteAsync(response, cancellationToken);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> sendAsync)
        : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _sendAsync = sendAsync;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return _sendAsync(request, cancellationToken);
        }
    }
}
