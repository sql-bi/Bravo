using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using Bravo.Platform.Windows.PowerBI.Service.Entra;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service.Entra;

// These tests run MSAL itself against FakeEntra and FakeSignInBrowser. None of them signs in to a tenant, shows
// a window or starts a browser. They sign in with the system browser because the Windows broker can't be
// replaced by a fake: broker sign-in is tested manually.
public sealed class MsalSignInClientTests : IDisposable
{
    private const string CacheFileName = "test-token-cache.bin";

    private readonly TemporaryFolder _folder = new();
    private readonly FakeEntra _entra = new();
    private readonly FakeSignInBrowser _browser = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public async Task SignInInteractivelyAsync_UserSignsInWithSystemBrowser_ReturnsAccountAndCredential()
    {
        var attempt = await SignInInteractivelyAsync(CreateClient());

        Assert.Equal(SignInOutcome.Succeeded, attempt.Outcome);
        Assert.Equal("account-uid.tenant-utid", attempt.Account?.Id);
        Assert.Equal(FakeEntra.UserPrincipalName, attempt.Account?.UserPrincipalName);
        Assert.Equal("Test User", attempt.Account?.DisplayName);
        var token = await GetCredential(attempt).GetAccessTokenAsync(TestContext.Current.CancellationToken);
        Assert.Equal(FakeEntra.AccessToken, token.Value);
    }

    // The sign-in page belongs to the environment's authority and has the parameters that 1.0.x sends: it
    // suggests the account that the web UI named, lets the user choose the account, and offers only work or
    // school accounts.
    [Fact]
    public async Task SignInInteractivelyAsync_SystemBrowser_OpensAuthoritySignInPageWithBrowserLauncher()
    {
        await SignInInteractivelyAsync(CreateClient());

        var page = Assert.Single(_browser.OpenedSignInPages);
        var query = HttpUtility.ParseQueryString(page.Query);
        Assert.Equal("https://login.bravo.test/common/oauth2/v2.0/authorize", page.GetLeftPart(UriPartial.Path));
        Assert.Equal(FakeServiceCredential.Environment.ClientId, query["client_id"]);
        Assert.Equal(FakeEntra.UserPrincipalName, query["login_hint"]);
        Assert.Equal("select_account", query["prompt"]);
        Assert.Equal("0", query["msafed"]);
        Assert.Contains("https://analysis.bravo.test/powerbi/api/.default", query["scope"], StringComparison.Ordinal);
        Assert.StartsWith("http://localhost:", query["redirect_uri"], StringComparison.Ordinal);
    }

    // A new client stands for the next application start, which signs the account in silently from the token
    // cache file.
    [Fact]
    public async Task SignInSilentlyAsync_AccountSignedInBefore_SignsInFromTokenCacheFile()
    {
        await SignInInteractivelyAsync(CreateClient());
        _entra.RequestUrls.Clear();

        var attempt = await CreateClient().SignInSilentlyAsync(
            FakeServiceCredential.Environment,
            FakeEntra.UserPrincipalName.ToUpperInvariant(),
            SignInMethod.SystemBrowser,
            TestContext.Current.CancellationToken);

        Assert.Equal(SignInOutcome.Succeeded, attempt.Outcome);
        Assert.Equal(FakeEntra.UserPrincipalName, attempt.Account?.UserPrincipalName);
        Assert.DoesNotContain(_entra.RequestUrls, IsTokenRequest);
        Assert.Single(_browser.OpenedSignInPages);
        Assert.True(File.Exists(_folder.Combine(CacheFileName)));
    }

    [Fact]
    public async Task SignInSilentlyAsync_AccountNeverSignedIn_ReturnsInteractionRequiredWithoutTokenRequest()
    {
        var attempt = await CreateClient().SignInSilentlyAsync(
            FakeServiceCredential.Environment, FakeEntra.UserPrincipalName, SignInMethod.SystemBrowser, TestContext.Current.CancellationToken);

        Assert.Equal(SignInOutcome.InteractionRequired, attempt.Outcome);
        Assert.DoesNotContain(_entra.RequestUrls, IsTokenRequest);
        Assert.Empty(_browser.OpenedSignInPages);
    }

    [Fact]
    public async Task SignOutAsync_SignedInAccount_NextSilentSignInRequiresInteraction()
    {
        var signedIn = await SignInInteractivelyAsync(CreateClient());

        await GetCredential(signedIn).SignOutAsync(TestContext.Current.CancellationToken);

        var attempt = await CreateClient().SignInSilentlyAsync(
            FakeServiceCredential.Environment, FakeEntra.UserPrincipalName, SignInMethod.SystemBrowser, TestContext.Current.CancellationToken);
        Assert.Equal(SignInOutcome.InteractionRequired, attempt.Outcome);
    }

    // A refresh for a connection of the Analysis Services client library sends a new token request to Microsoft
    // Entra ID.
    [Fact]
    public async Task RefreshAccessTokenAsync_SignedInAccount_RequestsNewTokenFromEntra()
    {
        var signedIn = await SignInInteractivelyAsync(CreateClient());
        _entra.RequestUrls.Clear();

        var token = await GetCredential(signedIn).RefreshAccessTokenAsync(TestContext.Current.CancellationToken);

        Assert.Equal(FakeEntra.AccessToken, token.Value);
        Assert.Contains(_entra.RequestUrls, IsTokenRequest);
    }

    [Fact]
    public async Task SignInInteractivelyAsync_NoParentWindow_ThrowsSignInFailedWithoutOpeningSignInPage()
    {
        var client = CreateClient(windowHandle: null);

        var exception = await Assert.ThrowsAsync<BravoException>(() => SignInInteractivelyAsync(client));

        Assert.Equal(ErrorCode.SignInFailed, exception.Code);
        Assert.Empty(_browser.OpenedSignInPages);
    }

    // The host's HTTP client throws a BravoException when a request can't reach its server, for example when a
    // proxy requires credentials. The web UI must get that error, whatever MSAL does with it.
    [Fact]
    public async Task SignInInteractivelyAsync_HttpClientThrowsBravoException_RethrowsIt()
    {
        _entra.RequestException = new BravoException(ErrorCode.ProxyAuthenticationRequired, "The proxy server requires credentials.");

        var exception = await Assert.ThrowsAsync<BravoException>(() => SignInInteractivelyAsync(CreateClient()));

        Assert.Same(_entra.RequestException, exception);
    }

    // MSAL sends its requests with the host's HttpClient, so it is MSAL that sees the client's timeout.
    [Fact]
    public async Task SignInInteractivelyAsync_HttpClientTimeout_ThrowsServerUnreachable()
    {
        _entra.RequestException = new TaskCanceledException(
            "The request was canceled due to the configured HttpClient.Timeout.",
            new TimeoutException());

        var exception = await Assert.ThrowsAsync<BravoException>(() => SignInInteractivelyAsync(CreateClient()));

        Assert.Equal(ErrorCode.ServerUnreachable, exception.Code);
    }

    [Fact]
    public async Task SignInInteractivelyAsync_CallerCancels_ThrowsOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateClient().SignInInteractivelyAsync(
            FakeServiceCredential.Environment, FakeEntra.UserPrincipalName, SignInMethod.SystemBrowser, claims: null, cancellation.Token));
    }

    private MsalSignInClient CreateClient(nint? windowHandle = 0x1234)
    {
        var options = new EntraClientOptions
        {
            TokenCacheFolder = _folder.Path,
            TokenCacheFileName = CacheFileName,
            BrokerTitle = "Bravo tests",
        };

        // The HttpClient doesn't dispose the handler: every MsalSignInClient of a test sends its requests to the
        // same FakeEntra, as every application start sends them to the same Microsoft Entra ID.
        var httpClient = new HttpClient(_entra, disposeHandler: false);

        return new MsalSignInClient(httpClient, new FakeParentWindowProvider(windowHandle), _browser, options, NullLoggerFactory.Instance);
    }

    private static async Task<SignInAttempt> SignInInteractivelyAsync(MsalSignInClient client)
    {
        // MSAL waits for the browser with no timeout of its own. If the fake browser never completes the
        // sign-in, the test must fail instead of hanging the run.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        return await client.SignInInteractivelyAsync(
            FakeServiceCredential.Environment, FakeEntra.UserPrincipalName, SignInMethod.SystemBrowser, claims: null, timeout.Token);
    }

    // MSAL sends a token request to the token endpoint of the authority, or to the one of the account's tenant.
    private static bool IsTokenRequest(string url)
    {
        return url.EndsWith("/oauth2/v2.0/token", StringComparison.Ordinal);
    }

    private static IServiceCredential GetCredential(SignInAttempt attempt)
    {
        return attempt.Credential ?? throw new InvalidOperationException("The sign-in attempt did not succeed.");
    }
}
