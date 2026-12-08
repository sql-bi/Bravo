using System;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Bravo.Core.Errors;
using Bravo.Core.PowerBIService;
using Bravo.Desktop.Tests;
using Bravo.Platform.Windows.PowerBIService;
using Microsoft.Identity.Client;
using Xunit;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Bravo.Platform.Windows.Tests.PowerBIService;

// These tests run the sign-in library itself against TestEntra and TestSignInBrowser. None of them signs in to a
// tenant, shows a window, or starts a browser. The client is created without the broker options, so the client
// that would use the Windows broker uses the system browser too. The broker can't be replaced by a test double, so
// it's checked by hand.
public sealed class MsalSignInClientTests : IDisposable
{
    private const string TokenCacheFileName = "entra-token-cache.bin";

    private readonly TemporaryDirectory _directory = new();
    private readonly TestEntra _entra = new();
    private readonly TestSignInBrowser _browser = new();
    private readonly RecordingLogger<MsalSignInClient> _logger = new();

    // MSAL throttles, for the whole process, a request that Microsoft Entra ID answered with a server error or with an
    // error that requires interaction, so each test signs in with a client ID of its own.
    private readonly PowerBIEnvironment _environment = TestPowerBIService.Environment with { ClientId = Guid.NewGuid().ToString() };

    public void Dispose()
    {
        _directory.Dispose();
    }

    [Fact]
    public async Task SignInAsync_AccountSignsIn_ReturnsItsCredential()
    {
        var start = TimeProvider.System.GetUtcNow();

        var credential = await SignInAsync(CreateClient(), SignInMethod.SystemBrowser);

        Assert.NotNull(credential);
        Assert.Equal("account-uid.tenant-utid", credential.Account.Id);
        Assert.Equal(TestEntra.UserPrincipalName, credential.Account.UserPrincipalName);
        Assert.Equal("Test User", credential.Account.DisplayName);
        var accessToken = await credential.GetAccessTokenAsync(TestContext.Current.CancellationToken);
        Assert.Equal(TestEntra.AccessToken, accessToken.Token);
        Assert.InRange(accessToken.ExpiresOn, start.AddMinutes(59), TimeProvider.System.GetUtcNow().AddMinutes(61));
    }

    // The Analysis Services client library asks for a new token shortly before the token of a connection expires.
    // The cached token is still valid then, so without a forced refresh MSAL would return it again.
    [Fact]
    public async Task RefreshAccessTokenAsync_CachedTokenStillValid_GetsANewTokenFromEntra()
    {
        var credential = await SignInAsync(CreateClient(), SignInMethod.SystemBrowser);
        var requestCount = _entra.TokenRequestCount;
        await credential!.GetAccessTokenAsync(TestContext.Current.CancellationToken);
        Assert.Equal(requestCount, _entra.TokenRequestCount);

        var accessToken = await credential.RefreshAccessTokenAsync(TestContext.Current.CancellationToken);

        Assert.Equal(requestCount + 1, _entra.TokenRequestCount);
        Assert.Equal(TestEntra.AccessToken, accessToken.Token);
    }

    // The page lets the user choose the account that the web UI suggested, and offers only work or school
    // accounts.
    [Fact]
    public async Task SignInAsync_SignInPage_IsOnTheAuthorityWithTheParametersOfTheEnvironmentAndTheAccount()
    {
        await SignInAsync(CreateClient(), SignInMethod.SystemBrowser);

        var page = Assert.Single(_browser.SignInPages);
        var query = HttpUtility.ParseQueryString(page.Query);
        Assert.Equal("https://login.bravo.test/common/oauth2/v2.0/authorize", page.GetLeftPart(UriPartial.Path));
        Assert.Equal(_environment.ClientId, query["client_id"]);
        Assert.Equal(TestEntra.UserPrincipalName, query["login_hint"]);
        Assert.Equal("select_account", query["prompt"]);
        Assert.Equal("0", query["msafed"]);
        Assert.Contains("https://analysis.bravo.test/powerbi/api/.default", query["scope"], StringComparison.Ordinal);
        Assert.StartsWith("http://localhost:", query["redirect_uri"], StringComparison.Ordinal);
        Assert.Null(query["claims"]);
    }

    [Fact]
    public async Task SignInAsync_AccountWithValidTokens_SignsInWithoutAPage()
    {
        var client = CreateClient();
        await SignInAsync(client, SignInMethod.SystemBrowser);

        var credential = await SignInAsync(client, SignInMethod.SystemBrowser);

        Assert.NotNull(credential);
        Assert.Single(_browser.SignInPages);
    }

    // A new client stands for the next start of the application, which signs the account in from the token cache
    // file.
    [Fact]
    public async Task SignInSilentlyAsync_AccountSignedInBeforeTheStart_SignsInFromTheTokenCacheFile()
    {
        await SignInAsync(CreateClient(), SignInMethod.SystemBrowser);
        var requestCount = _entra.TokenRequestCount;

        var credential = await CreateClient().SignInSilentlyAsync(
            _environment,
            TestEntra.UserPrincipalName.ToUpperInvariant(),
            SignInMethod.Broker,
            TestContext.Current.CancellationToken);

        Assert.Equal(TestEntra.UserPrincipalName, credential?.Account.UserPrincipalName);
        Assert.Equal(requestCount, _entra.TokenRequestCount);
        Assert.True(File.Exists(_directory.Combine(TokenCacheFileName)));
    }

    [Fact]
    public async Task SignInSilentlyAsync_AccountThatNeverSignedIn_ReturnsNullWithoutATokenRequest()
    {
        var credential = await CreateClient().SignInSilentlyAsync(
            _environment, TestEntra.UserPrincipalName, SignInMethod.Broker, TestContext.Current.CancellationToken);

        Assert.Null(credential);
        Assert.Equal(0, _entra.TokenRequestCount);
        Assert.Empty(_browser.SignInPages);
    }

    // A policy of the organization, such as one that requires multifactor authentication, can answer the renewal of
    // a token with a claims challenge, which the sign-in page must receive.
    [Fact]
    public async Task SignInAsync_RenewalAnsweredWithAClaimsChallenge_PassesTheClaimsToTheSignInPage()
    {
        var client = CreateClient();
        _entra.ExpiresIn = 60;
        await SignInAsync(client, SignInMethod.SystemBrowser);
        _entra.AddTokenError("""
            {
              "error": "interaction_required",
              "error_description": "Multifactor authentication is required.",
              "error_codes": [50076],
              "claims": "{\"access_token\":{\"capolids\":{\"essential\":true,\"values\":[\"policy-id\"]}}}"
            }
            """);

        await SignInAsync(client, SignInMethod.SystemBrowser);

        var query = HttpUtility.ParseQueryString(_browser.SignInPages[1].Query);
        Assert.Contains("policy-id", query["claims"], StringComparison.Ordinal);
    }

    // The first token request stands in for a broker that fails without an error from Microsoft Entra ID.
    [Fact]
    public async Task SignInAsync_BrokerFailsWithoutAnEntraError_ContinuesOnceInTheSystemBrowser()
    {
        _entra.AddTokenError("""{ "error": "invalid_request", "error_description": "The broker failed." }""");

        var credential = await SignInAsync(CreateClient(), SignInMethod.Broker);

        Assert.NotNull(credential);
        Assert.Equal(2, _browser.SignInPages.Count);
        var warning = Assert.Single(_logger.Records, record => record.Level == LogLevel.Warning);
        Assert.Contains("invalid_request", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("The broker failed", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignInAsync_BrokerAndSystemBrowserFail_ThrowsSignInFailedAfterTwoPages()
    {
        _entra.AddTokenError("""{ "error": "invalid_request", "error_description": "The broker failed." }""");
        _entra.AddTokenError("""{ "error": "invalid_request", "error_description": "The browser failed." }""");

        var exception = await Assert.ThrowsAsync<BravoException>(() => SignInAsync(CreateClient(), SignInMethod.Broker));

        Assert.Equal(ErrorCode.SignInFailed, exception.Code);
        Assert.Equal(2, _browser.SignInPages.Count);
    }

    // An error from Microsoft Entra ID, such as a Conditional Access policy that blocks the sign-in, would be the
    // same in the system browser.
    [Fact]
    public async Task SignInAsync_EntraRejectsTheBrokerSignIn_ThrowsSignInFailedWithTheErrorNumberOnly()
    {
        _entra.AddTokenError("""
            {
              "error": "invalid_grant",
              "error_description": "AADSTS53003: Access has been blocked for user@bravo.test.",
              "error_codes": [53003]
            }
            """);

        var exception = await Assert.ThrowsAsync<BravoException>(() => SignInAsync(CreateClient(), SignInMethod.Broker));

        Assert.Equal(ErrorCode.SignInFailed, exception.Code);
        Assert.Contains("AADSTS53003", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("user@bravo.test", exception.ToString(), StringComparison.Ordinal);
        Assert.Null(exception.InnerException);
        Assert.Single(_browser.SignInPages);
    }

    // Closing the window isn't an error, and it doesn't open the system browser.
    [Fact]
    public async Task SignInAsync_UserCancelsTheBrokerSignIn_ReturnsNullAfterOnePage()
    {
        _browser.CancelNextPage = true;

        var credential = await SignInAsync(CreateClient(), SignInMethod.Broker);

        Assert.Null(credential);
        Assert.Single(_browser.SignInPages);
    }

    [Fact]
    public async Task SignInAsync_NoOwnerWindow_SignsInWithTheSystemBrowser()
    {
        var credential = await SignInAsync(CreateClient(ownerWindowHandle: null), SignInMethod.Broker);

        Assert.NotNull(credential);
        var record = Assert.Single(_logger.Records);
        Assert.Contains("with SystemBrowser", record.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignInAsync_SystemBrowser_DoesNotNeedAnOwnerWindow()
    {
        var client = new MsalSignInClient(
            new HttpClient(_entra, disposeHandler: false),
            _browser,
            _ => throw new InvalidOperationException("The system browser doesn't need an owner window."),
            _directory.Path,
            brokerOptions: null,
            _logger);

        var credential = await SignInAsync(client, SignInMethod.SystemBrowser);

        Assert.NotNull(credential);
    }

    // The launcher of the application rejects a page that isn't on a Microsoft Entra ID sign-in site.
    [Fact]
    public async Task SignInAsync_LauncherRejectsTheSignInPage_ThrowsSignInFailed()
    {
        _browser.NextPageException = new ArgumentException("The URL isn't a Microsoft Entra ID sign-in page.");

        var exception = await Assert.ThrowsAsync<BravoException>(() => SignInAsync(CreateClient(), SignInMethod.SystemBrowser));

        Assert.Equal(ErrorCode.SignInFailed, exception.Code);
    }

    // The environment comes from the Power BI service, and the library refuses some values when it creates a client,
    // such as an authority without a tenant.
    [Fact]
    public async Task SignInAsync_EnvironmentThatTheLibraryRefuses_ThrowsSignInFailedWithoutARequest()
    {
        var environment = _environment with { Authority = new Uri("https://login.bravo.test/") };

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => SignInAsync(CreateClient(), SignInMethod.Broker, environment));

        Assert.Equal(ErrorCode.SignInFailed, exception.Code);
        Assert.Equal(0, _entra.TokenRequestCount);
        Assert.Empty(_browser.SignInPages);
    }

    // The message handler of the application throws a BravoException when a request doesn't reach its server, for
    // example when a proxy requires authentication. The web UI must get that error, and the system browser
    // wouldn't get through either.
    [Fact]
    public async Task SignInAsync_HttpClientThrowsABravoException_ThrowsItWithoutContinuingInTheSystemBrowser()
    {
        _entra.RequestException = new BravoException(ErrorCode.ProxyAuthenticationRequired, "The proxy server requires authentication.");

        var exception = await Assert.ThrowsAsync<BravoException>(() => SignInAsync(CreateClient(), SignInMethod.Broker));

        Assert.Same(_entra.RequestException, exception);
        Assert.Single(_browser.SignInPages);
    }

    // The library sends its requests with the HTTP client of the application, so it's the library that sees the
    // timeout of the client.
    [Fact]
    public async Task SignInAsync_HttpClientTimeout_ThrowsServerUnreachable()
    {
        _entra.RequestException = new TaskCanceledException(
            "The request was canceled due to the configured HttpClient.Timeout.", new TimeoutException());

        var exception = await Assert.ThrowsAsync<BravoException>(() => SignInAsync(CreateClient(), SignInMethod.Broker));

        Assert.Equal(ErrorCode.ServerUnreachable, exception.Code);
        Assert.Contains("didn't respond in time", exception.Message, StringComparison.Ordinal);
    }

    // An account that can't renew its token because Microsoft Entra ID is unavailable must not look signed out. The
    // library retries a server error once.
    [Fact]
    public async Task SignInSilentlyAsync_EntraUnavailableWhileTheTokenIsRenewed_ThrowsServerUnreachable()
    {
        var client = CreateClient();
        _entra.ExpiresIn = 60;
        await SignInAsync(client, SignInMethod.SystemBrowser);
        _entra.AddTokenError("""{ "error": "temporarily_unavailable" }""", HttpStatusCode.ServiceUnavailable);
        _entra.AddTokenError("""{ "error": "temporarily_unavailable" }""", HttpStatusCode.ServiceUnavailable);

        var exception = await Assert.ThrowsAsync<BravoException>(() => client.SignInSilentlyAsync(
            _environment, TestEntra.UserPrincipalName, SignInMethod.SystemBrowser, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServerUnreachable, exception.Code);
        Assert.Contains("login.bravo.test", exception.Message, StringComparison.Ordinal);
    }

    // The accounts sign in, and keep their tokens in memory.
    [Fact]
    public async Task SignInAsync_TokenCacheDirectoryCannotBeCreated_SignsInAndLogsAWarning()
    {
        File.WriteAllText(_directory.Combine("file"), string.Empty);
        var client = CreateClient(tokenCacheDirectory: _directory.Combine("file", "cache"));

        Assert.NotNull(await SignInAsync(client, SignInMethod.SystemBrowser));
        Assert.NotNull(await SignInAsync(client, SignInMethod.SystemBrowser));

        Assert.Single(_browser.SignInPages);
        Assert.Single(_logger.Records, record => record.Level == LogLevel.Warning);
    }

    // The message of the exception that Windows throws has the URL of the page, which names the account.
    [Fact]
    public async Task SignInAsync_WindowsCannotOpenTheSignInPage_ThrowsSignInFailedWithoutTheUrl()
    {
        _browser.NextPageException = new Win32Exception(
            1155, "An error occurred trying to start process 'https://login.bravo.test/?login_hint=user%40bravo.test'.");

        var exception = await Assert.ThrowsAsync<BravoException>(() => SignInAsync(CreateClient(), SignInMethod.SystemBrowser));

        Assert.Equal(ErrorCode.SignInFailed, exception.Code);
        Assert.Contains("1155", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("bravo.test", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignInAsync_CallerCancels_ThrowsOperationCanceledException()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CreateClient().SignInAsync(
            _environment, TestEntra.UserPrincipalName, SignInMethod.Broker, cancellation.Token));
    }

    [Fact]
    public async Task SignOutAsync_SignedInAccount_RemovesItFromTheTokenCache()
    {
        var client = CreateClient();
        var credential = await SignInAsync(client, SignInMethod.Broker);

        await client.SignOutAsync(_environment, SignInMethod.Broker, TestContext.Current.CancellationToken);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => credential!.GetAccessTokenAsync(TestContext.Current.CancellationToken));
        Assert.Equal(ErrorCode.SignInRequired, exception.Code);
        exception = await Assert.ThrowsAsync<BravoException>(
            () => credential!.RefreshAccessTokenAsync(TestContext.Current.CancellationToken));
        Assert.Equal(ErrorCode.SignInRequired, exception.Code);
        Assert.Null(await CreateClient().SignInSilentlyAsync(
            _environment, TestEntra.UserPrincipalName, SignInMethod.Broker, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("unknown_broker_error")]
    [InlineData("wam_runtime_init_failed")]
    [InlineData("WAM_provider_error_3399614476")]
    [InlineData("initialize_process_security_error")]
    public void CanContinueInBrowser_FailureOfTheBroker_ReturnsTrue(string errorCode)
    {
        Assert.True(CanContinueInBrowser(new MsalClientException(errorCode, "The broker failed.")));
        Assert.True(CanContinueInBrowser(new MsalServiceException(errorCode, "The broker failed.")));
    }

    [Fact]
    public void CanContinueInBrowser_CancelErrorOfEntraTimeoutOrNetworkFailure_ReturnsFalse()
    {
        var networkFailure = new BravoException(ErrorCode.ServerUnreachable, "The server can't be reached.");

        Assert.False(CanContinueInBrowser(
            new MsalClientException(MsalError.AuthenticationCanceledError, "The user canceled.")));

        // The broker reports an error of Microsoft Entra ID with the number in its message only.
        Assert.False(CanContinueInBrowser(
            new MsalServiceException("unknown_broker_error", "AADSTS53003: Access has been blocked by Conditional Access policies.")));
        Assert.False(CanContinueInBrowser(
            new MsalServiceException(MsalError.RequestTimeout, "The request timed out.")));
        Assert.False(CanContinueInBrowser(
            new MsalServiceException("unknown_broker_error", "No network.") { IsRetryable = true }));
        Assert.False(CanContinueInBrowser(
            new MsalServiceException("unknown_error", "The request failed.", new HttpRequestException("Failed.", networkFailure))));
    }

    [Fact]
    public void CreateFailure_NetworkFailureInsideTheException_ReturnsIt()
    {
        var networkFailure = new BravoException(ErrorCode.SecureConnectionFailed, "The secure connection failed.");
        var exception = new MsalServiceException("unknown_error", "The request failed.", new HttpRequestException("Failed.", networkFailure));

        Assert.Same(networkFailure, MsalSignInClient.CreateFailure(exception, TestPowerBIService.Environment.Authority));
    }

    [Fact]
    public void CreateFailure_RequestTimeout_ReturnsServerUnreachableForTheAuthority()
    {
        var exception = new MsalServiceException(MsalError.RequestTimeout, "The request timed out.", new TaskCanceledException());

        var failure = MsalSignInClient.CreateFailure(exception, TestPowerBIService.Environment.Authority);

        Assert.Equal(ErrorCode.ServerUnreachable, failure.Code);
        Assert.Contains("login.bravo.test", failure.Message, StringComparison.Ordinal);
    }

    // The broker reports that it has no network as a retryable error, without an exception of the HTTP client.
    [Fact]
    public void CreateFailure_RetryableError_ReturnsServerUnreachableForTheAuthority()
    {
        var exception = new MsalServiceException("3399548929", "No network.") { IsRetryable = true };

        var failure = MsalSignInClient.CreateFailure(exception, TestPowerBIService.Environment.Authority);

        Assert.Equal(ErrorCode.ServerUnreachable, failure.Code);
        Assert.Contains("login.bravo.test", failure.Message, StringComparison.Ordinal);
    }

    // The message of a library exception can contain the response of Microsoft Entra ID, which names the account.
    [Fact]
    public void CreateFailure_OtherFailure_ReturnsSignInFailedWithTheErrorCodeOnly()
    {
        var exception = new MsalClientException("unknown_broker_error", "The broker failed for user@bravo.test.");

        var failure = MsalSignInClient.CreateFailure(exception, TestPowerBIService.Environment.Authority);

        Assert.Equal(ErrorCode.SignInFailed, failure.Code);
        Assert.Contains("unknown_broker_error", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("user@bravo.test", failure.ToString(), StringComparison.Ordinal);
        Assert.Null(failure.InnerException);
    }

    private static bool CanContinueInBrowser(MsalException exception)
    {
        return MsalSignInClient.CanContinueInBrowser(exception, TestPowerBIService.Environment.Authority);
    }

    private MsalSignInClient CreateClient(nint? ownerWindowHandle = 0x1234, string? tokenCacheDirectory = null)
    {
        // The HTTP client doesn't dispose the handler. Every client of a test sends its requests to the same
        // TestEntra, as every start of the application sends them to the same Microsoft Entra ID.
        return new MsalSignInClient(
            new HttpClient(_entra, disposeHandler: false),
            _browser,
            _ => Task.FromResult(ownerWindowHandle),
            tokenCacheDirectory ?? _directory.Path,
            brokerOptions: null,
            _logger);
    }

    private async Task<IPowerBICredential?> SignInAsync(
        MsalSignInClient client,
        SignInMethod method,
        PowerBIEnvironment? environment = null)
    {
        // The library waits for the browser without a timeout of its own. If the test browser never completes the
        // sign-in, the test must fail instead of hanging.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        return await client.SignInAsync(
            environment ?? _environment, TestEntra.UserPrincipalName, method, timeout.Token);
    }
}
