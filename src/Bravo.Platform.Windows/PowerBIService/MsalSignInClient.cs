using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Browser;
using Bravo.Core.Errors;
using Bravo.Core.Hosting;
using Bravo.Core.Network;
using Bravo.Core.PowerBIService;
using Microsoft.Extensions.Logging;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Broker;
using Microsoft.Identity.Client.Extensions.Msal;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;

namespace Bravo.Platform.Windows.PowerBIService;

// Only this class calls the sign-in library, the Microsoft Authentication Library (MSAL). An MsalException
// never becomes the inner exception of a BravoException and is never logged, because its message can contain the
// response of Microsoft Entra ID, which names the account and the tenant. The error that reaches the
// web UI and the log has only the error code of the library, the error numbers of Microsoft Entra ID, and the
// correlation ID, with which an administrator finds the sign-in in the sign-in log of the tenant.
/// <summary>
/// Signs accounts in to Microsoft Entra ID with the Microsoft Authentication Library, through the Windows broker or
/// the system browser.
/// </summary>
public sealed partial class MsalSignInClient : IEntraSignInClient
{
    // The redirect URI of a sign-in in the system browser, on which the library listens on a port that it chooses:
    // https://learn.microsoft.com/entra/msal/dotnet/acquiring-tokens/using-web-browsers
    // A client with the broker needs it too, because the library uses the system browser on a computer where the
    // broker can't be used.
    private const string LoopbackRedirectUri = "http://localhost";

    // This isn't the name of the token cache of earlier releases, which have a cache file in another format and can
    // still run later for the same user.
    private const string TokenCacheFileName = "entra-token-cache.bin";

    private static readonly ImmutableArray<SignInMethod> s_brokerThenBrowser = [SignInMethod.Broker, SignInMethod.SystemBrowser];
    private static readonly ImmutableArray<SignInMethod> s_browserOnly = [SignInMethod.SystemBrowser];

    private readonly HttpClient _httpClient;
    private readonly IBrowserLauncher _browserLauncher;
    private readonly Func<CancellationToken, Task<nint?>> _getOwnerWindowHandleAsync;
    private readonly string _tokenCacheDirectory;
    private readonly BrokerOptions? _brokerOptions;
    private readonly ILogger<MsalSignInClient> _logger;
    private readonly Lazy<Task<MsalCacheHelper?>> _tokenCache;

    private readonly Lock _clientsLock = new();

    // One client for each client ID, authority, and method, kept for the life of the process, as the library
    // recommends. All the clients share the token cache.
    private readonly Dictionary<(string ClientId, string Authority, SignInMethod Method), IPublicClientApplication> _clients = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="MsalSignInClient"/> class.
    /// </summary>
    /// <param name="httpClient">
    /// The client that sends the requests of the library to Microsoft Entra ID, created with
    /// <c>IHttpClientFactory</c>. The Windows broker and the system browser send their own requests.
    /// </param>
    /// <param name="browserLauncher">Opens the sign-in page in the system browser.</param>
    /// <param name="getOwnerWindowHandleAsync">
    /// Returns the handle of the window that owns the window of the Windows broker, or <see langword="null"/> if the
    /// application has no window, in which case the system browser is used.
    /// </param>
    /// <param name="environment">The host environment, whose data directory holds the token cache file.</param>
    /// <param name="logger">The logger.</param>
    public MsalSignInClient(
        HttpClient httpClient,
        IBrowserLauncher browserLauncher,
        Func<CancellationToken, Task<nint?>> getOwnerWindowHandleAsync,
        BravoHostEnvironment environment,
        ILogger<MsalSignInClient> logger)
        : this(
            httpClient,
            browserLauncher,
            getOwnerWindowHandleAsync,
            environment.AppDataDirectory,
            new BrokerOptions(BrokerOptions.OperatingSystems.Windows) { Title = BravoHostEnvironment.ProductName },
            logger)
    {
    }

    // Tests pass no broker options, so that the client that would use the broker uses the system browser too, and
    // no test can reach the Windows broker.
    internal MsalSignInClient(
        HttpClient httpClient,
        IBrowserLauncher browserLauncher,
        Func<CancellationToken, Task<nint?>> getOwnerWindowHandleAsync,
        string tokenCacheDirectory,
        BrokerOptions? brokerOptions,
        ILogger<MsalSignInClient> logger)
    {
        _httpClient = httpClient;
        _browserLauncher = browserLauncher;
        _getOwnerWindowHandleAsync = getOwnerWindowHandleAsync;
        _tokenCacheDirectory = tokenCacheDirectory;
        _brokerOptions = brokerOptions;
        _logger = logger;

        // Open the file at the first sign-in, not at startup, so that a run that never signs in doesn't open it.
        _tokenCache = new Lazy<Task<MsalCacheHelper?>>(CreateTokenCacheAsync);
    }

    public async Task<IPowerBICredential?> SignInSilentlyAsync(
        PowerBIEnvironment environment,
        string loginHint,
        SignInMethod method,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(loginHint);

        var (credential, _) = await TrySignInSilentlyAsync(environment, loginHint, method, cancellationToken).ConfigureAwait(false);

        return credential;
    }

    public async Task<IPowerBICredential?> SignInAsync(
        PowerBIEnvironment environment,
        string loginHint,
        SignInMethod method,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(loginHint);

        // An account whose tokens are still valid signs in without a window.
        var (credential, claims) = await TrySignInSilentlyAsync(environment, loginHint, method, cancellationToken).ConfigureAwait(false);
        if (credential is not null)
        {
            return credential;
        }

        try
        {
            // The window of the broker needs the main form as its owner, so that it doesn't open behind the
            // application: https://learn.microsoft.com/entra/msal/dotnet/acquiring-tokens/desktop-mobile/wam
            // The system browser needs no window.
            if (method == SignInMethod.Broker
                && await _getOwnerWindowHandleAsync(cancellationToken).ConfigureAwait(false) is { } ownerWindowHandle)
            {
                try
                {
                    return await SignInInteractivelyAsync(environment, loginHint, claims, ownerWindowHandle, cancellationToken).ConfigureAwait(false);
                }
                catch (MsalException exception) when (CanContinueInBrowser(exception, environment.Authority))
                {
                    // The broker failed, but Microsoft Entra ID didn't reject the sign-in. The broker doesn't work on
                    // this computer, and the sign-in can still succeed in the system browser.
                    Log.BrokerFailed(_logger, exception.ErrorCode);
                }
            }

            return await SignInInteractivelyAsync(environment, loginHint, claims, ownerWindowHandle: null, cancellationToken).ConfigureAwait(false);
        }
        catch (MsalClientException exception) when (exception.ErrorCode == MsalError.AuthenticationCanceledError)
        {
            // The user closed the window without signing in, which isn't an error.
            return null;
        }
        catch (Exception exception) when (exception is MsalException or HttpRequestException)
        {
            throw CreateFailure(exception, environment.Authority);
        }
    }

    public async Task SignOutAsync(PowerBIEnvironment environment, SignInMethod method, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(environment);

        // Through the client with the broker, the library also signs each account out of the broker for this
        // application. The client without the broker also finds an account that only its memory holds, if the token
        // cache couldn't be saved to the file.
        foreach (var clientMethod in GetClientMethods(method))
        {
            var client = await GetClientAsync(environment, clientMethod).ConfigureAwait(false);
            try
            {
                foreach (var account in await client.GetAccountsAsync().ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        await client.RemoveAsync(account).ConfigureAwait(false);
                    }
                    catch (MsalException exception)
                    {
                        Log.AccountNotRemoved(_logger, exception.ErrorCode);
                    }
                }
            }
            catch (MsalException exception)
            {
                Log.AccountNotRemoved(_logger, exception.ErrorCode);
            }
        }
    }

    /// <summary>
    /// Determines whether a sign-in with the broker that failed with the specified exception can continue in the
    /// system browser. It can if the user didn't close the window, Microsoft Entra ID didn't respond with an error,
    /// and the request didn't fail to reach Microsoft Entra ID at the specified authority.
    /// </summary>
    internal static bool CanContinueInBrowser(MsalException exception, Uri authority)
    {
        // Microsoft Entra ID responds with error numbers, such as AADSTS53003. The library documents them for
        // diagnostics only, and it fills them only from a response to its own requests, so for an error of the broker
        // the number can only be in the message. There's no other way to tell a response from Microsoft Entra ID from
        // a failure of the broker. The message is only searched, never logged.
        var isEntraError = exception is MsalServiceException { ErrorCodesForLogging.Count: > 0 }
            || exception.Message.Contains("AADSTS", StringComparison.Ordinal);

        return exception.ErrorCode != MsalError.AuthenticationCanceledError
            && !isEntraError
            && FindNetworkFailure(exception, authority) is null;
    }

    /// <summary>
    /// Returns the error to report for an exception that the library or the HTTP client threw for a request to
    /// the specified authority.
    /// </summary>
    internal static BravoException CreateFailure(Exception exception, Uri authority)
    {
        if (FindNetworkFailure(exception, authority) is { } networkFailure)
        {
            return networkFailure;
        }

        if (exception is not MsalException msalException)
        {
            return new BravoException(ErrorCode.SignInFailed, "The request to Microsoft Entra ID failed.", exception);
        }

        var message = $"The sign-in to Microsoft Entra ID failed with the error {msalException.ErrorCode}";
        if (msalException is MsalServiceException { ErrorCodesForLogging: { Count: > 0 } numbers })
        {
            message += $" (AADSTS{string.Join(", AADSTS", numbers)})";
        }

        message += string.IsNullOrEmpty(msalException.CorrelationId)
            ? "."
            : string.Create(CultureInfo.InvariantCulture, $". Correlation ID: {msalException.CorrelationId}.");

        return new BravoException(ErrorCode.SignInFailed, message);
    }

    // Returns the error to report if a request didn't reach Microsoft Entra ID, or Microsoft Entra ID is temporarily
    // unavailable, in which case no other method gets through either. Returns null for any other failure.
    private static BravoException? FindNetworkFailure(Exception exception, Uri authority)
    {
        // The message handler of the application threw this error inside the library, which wrapped it, for example
        // for a proxy that requires authentication.
        for (var current = exception.InnerException; current is not null; current = current.InnerException)
        {
            if (current is BravoException failure)
            {
                return failure;
            }
        }

        if (exception is MsalException { ErrorCode: MsalError.RequestTimeout })
        {
            // The library reports the timeout of the HTTP client with this error code. The inner exception is the
            // cancellation of the client, which contains no response.
            return NetworkFailure.CreateTimeout(authority, exception.InnerException ?? new TimeoutException());
        }

        if (exception is MsalException { IsRetryable: true } retryable)
        {
            // The library reports a server error or throttling of Microsoft Entra ID as a retryable error, and so does
            // the broker when it has no network.
            return new BravoException(
                ErrorCode.ServerUnreachable,
                $"Microsoft Entra ID at {authority.Host} can't be reached or is temporarily unavailable ({retryable.ErrorCode}).");
        }

        return null;
    }

    private static ImmutableArray<SignInMethod> GetClientMethods(SignInMethod method)
    {
        return method == SignInMethod.Broker ? s_brokerThenBrowser : s_browserOnly;
    }

    // Tries the clients of every method that the account might have signed in with, the broker first. On a
    // computer where the broker fails, an account last signed in through the system browser, and only that client
    // finds its tokens.
    private async Task<(IPowerBICredential? Credential, string? Claims)> TrySignInSilentlyAsync(
        PowerBIEnvironment environment,
        string loginHint,
        SignInMethod method,
        CancellationToken cancellationToken)
    {
        string? claims = null;
        foreach (var clientMethod in GetClientMethods(method))
        {
            var client = await GetClientAsync(environment, clientMethod).ConfigureAwait(false);
            try
            {
                var result = await client
                    .AcquireTokenSilent([environment.Scope], loginHint)
                    .ExecuteAsync(cancellationToken)
                    .ConfigureAwait(false);

                return (CreateCredential(client, result, environment, clientMethod), null);
            }
            catch (HttpRequestException exception)
            {
                throw CreateFailure(exception, environment.Authority);
            }
            catch (MsalException exception)
            {
                if (FindNetworkFailure(exception, environment.Authority) is { } networkFailure)
                {
                    throw networkFailure;
                }

                // This method can't sign the account in without a window. A claims challenge, such as a policy of the
                // organization that requires multifactor authentication, goes to the window.
                if (claims is null && exception is MsalServiceException { Claims: { Length: > 0 } challenge })
                {
                    claims = challenge;
                }
            }
        }

        return (null, claims);
    }

    private async Task<IPowerBICredential?> SignInInteractivelyAsync(
        PowerBIEnvironment environment,
        string loginHint,
        string? claims,
        nint? ownerWindowHandle,
        CancellationToken cancellationToken)
    {
        var method = ownerWindowHandle is null ? SignInMethod.SystemBrowser : SignInMethod.Broker;
        var client = await GetClientAsync(environment, method).ConfigureAwait(false);

        // The user always chooses the account, even if the browser remembers one, and only work or school accounts
        // are offered (msafed=0), which doesn't depend on the account and stays out of the cache key.
        var request = client
            .AcquireTokenInteractive([environment.Scope])
            .WithLoginHint(loginHint)
            .WithPrompt(Prompt.SelectAccount)
            .WithExtraQueryParameters(new Dictionary<string, (string Value, bool IncludeInCacheKey)> { ["msafed"] = ("0", false) })
            .WithUseEmbeddedWebView(false)
            .WithSystemWebViewOptions(new SystemWebViewOptions
            {
                OpenBrowserAsync = uri => OpenSignInPageAsync(uri, environment.Authority),
            });
        if (ownerWindowHandle is { } handle)
        {
            request = request.WithParentActivityOrWindow(handle);
        }

        if (claims is not null)
        {
            request = request.WithClaims(claims);
        }

        // The call doesn't need the UI thread, and it doesn't block a thread while the window is open.
        var result = await request.ExecuteAsync(cancellationToken).ConfigureAwait(false);

        return CreateCredential(client, result, environment, method);
    }

    private Task OpenSignInPageAsync(Uri uri, Uri authority)
    {
        try
        {
            _browserLauncher.OpenSignInPage(uri, authority);
        }
        catch (ArgumentException)
        {
            throw new BravoException(
                ErrorCode.SignInFailed, $"The sign-in page is on {uri.Host}, which isn't a Microsoft Entra ID sign-in site.");
        }
        catch (Win32Exception exception)
        {
            // The message of the exception has the URL of the page, which names the account, so it isn't the inner
            // exception.
            throw new BravoException(
                ErrorCode.SignInFailed,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Windows couldn't open the sign-in page in the default browser (error {exception.NativeErrorCode})."));
        }

        return Task.CompletedTask;
    }

    private MsalCredential CreateCredential(
        IPublicClientApplication client,
        AuthenticationResult result,
        PowerBIEnvironment environment,
        SignInMethod method)
    {
        Log.SignedIn(_logger, method, result.AuthenticationResultMetadata.TokenSource);

        var account = new SignedInAccount
        {
            Id = result.Account.HomeAccountId?.Identifier ?? result.UniqueId,
            UserPrincipalName = result.Account.Username,
            DisplayName = result.ClaimsPrincipal?.FindFirst("name")?.Value,
        };

        return new MsalCredential(client, result.Account, account, environment);
    }

    private async Task<IPublicClientApplication> GetClientAsync(PowerBIEnvironment environment, SignInMethod method)
    {
        // The token cache is open before a client is added, so that no caller gets a client whose tokens aren't saved
        // to the file.
        var tokenCache = await _tokenCache.Value.ConfigureAwait(false);
        var key = (environment.ClientId, environment.Authority.AbsoluteUri, method);
        lock (_clientsLock)
        {
            if (!_clients.TryGetValue(key, out var client))
            {
                client = CreateClient(environment, method);
                tokenCache?.RegisterCache(client.UserTokenCache);
                _clients.Add(key, client);
            }

            return client;
        }
    }

    private IPublicClientApplication CreateClient(PowerBIEnvironment environment, SignInMethod method)
    {
        try
        {
            var builder = PublicClientApplicationBuilder.Create(environment.ClientId)
                .WithAuthority(environment.Authority.AbsoluteUri)
                .WithRedirectUri(LoopbackRedirectUri)
                .WithHttpClientFactory(new MsalHttpClientFactory(_httpClient));
            if (method == SignInMethod.Broker && _brokerOptions is not null)
            {
                builder = builder.WithBroker(_brokerOptions);
            }

            return builder.Build();
        }
        catch (Exception exception) when (exception is MsalClientException or ArgumentException)
        {
            // The environment comes from the Power BI service. The library rejects, for example, an authority
            // without a tenant.
            var reason = exception is MsalClientException msalException ? msalException.ErrorCode : "the authority isn't valid";
            throw new BravoException(
                ErrorCode.SignInFailed,
                $"The sign-in library can't use the {environment.Name} environment that the Power BI service returned ({reason}).");
        }
    }

    // Returns null if the file can't be used. The clients then keep their tokens in memory, so the accounts sign in,
    // but they must sign in again the next time the application starts. The tokens are never saved without
    // encryption.
    private async Task<MsalCacheHelper?> CreateTokenCacheAsync()
    {
        try
        {
            // Windows encrypts the file for the user, which is the storage that Microsoft recommends for desktop
            // applications: https://learn.microsoft.com/entra/msal/dotnet/how-to/token-cache-serialization
            var properties = new StorageCreationPropertiesBuilder(TokenCacheFileName, _tokenCacheDirectory).Build();
            var tokenCache = await MsalCacheHelper.CreateAsync(properties).ConfigureAwait(false);

            // Write and read a test value, so that a file that can't be written or a profile without Windows data
            // protection fails here instead of at the end of a sign-in.
            tokenCache.VerifyPersistence();

            return tokenCache;
        }
        catch (Exception exception) when (exception is MsalCachePersistenceException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Creating the helper can also fail before the check, for a directory that can't be created, or with
            // InvalidOperationException for a lock file that another process keeps locked.
            Log.TokenCacheNotSaved(_logger, exception);

            return null;
        }
    }

    // The library asks for a client for every request, never disposes it, and must not get a new client each time:
    // https://learn.microsoft.com/entra/msal/dotnet/advanced/httpclient
    private sealed class MsalHttpClientFactory(HttpClient httpClient) : IMsalHttpClientFactory
    {
        private readonly HttpClient _httpClient = httpClient;

        public HttpClient GetHttpClient()
        {
            return _httpClient;
        }
    }

    // Acquires the tokens of the account from the client that signed it in, without user interaction.
    private sealed class MsalCredential(
        IPublicClientApplication client,
        IAccount msalAccount,
        SignedInAccount account,
        PowerBIEnvironment environment) : IPowerBICredential
    {
        private readonly IPublicClientApplication _client = client;
        private readonly IAccount _msalAccount = msalAccount;
        private readonly PowerBIEnvironment _environment = environment;

        public SignedInAccount Account { get; } = account;

        public Task<PowerBIAccessToken> GetAccessTokenAsync(CancellationToken cancellationToken)
        {
            return AcquireTokenSilentAsync(forceRefresh: false, cancellationToken);
        }

        public Task<PowerBIAccessToken> RefreshAccessTokenAsync(CancellationToken cancellationToken)
        {
            return AcquireTokenSilentAsync(forceRefresh: true, cancellationToken);
        }

        private async Task<PowerBIAccessToken> AcquireTokenSilentAsync(bool forceRefresh, CancellationToken cancellationToken)
        {
            try
            {
                // With forceRefresh, the library ignores the cached access token and uses the refresh token:
                // https://learn.microsoft.com/dotnet/api/microsoft.identity.client.acquiretokensilentparameterbuilder.withforcerefresh
                var result = await _client
                    .AcquireTokenSilent([_environment.Scope], _msalAccount)
                    .WithForceRefresh(forceRefresh)
                    .ExecuteAsync(cancellationToken)
                    .ConfigureAwait(false);

                return new PowerBIAccessToken(result.AccessToken, result.ExpiresOn);
            }
            catch (MsalUiRequiredException)
            {
                // A credential never shows a window. The web UI answers this error with its sign-in dialog.
                throw new BravoException(ErrorCode.SignInRequired, "The account must sign in to the Power BI service again.");
            }
            catch (Exception exception) when (exception is MsalException or HttpRequestException)
            {
                throw CreateFailure(exception, _environment.Authority);
            }
        }
    }

    private static partial class Log
    {
        [LoggerMessage(
            EventId = 1,
            Level = LogLevel.Information,
            Message = "Signed in to Microsoft Entra ID with {Method}. Token source: {TokenSource}.")]
        public static partial void SignedIn(ILogger logger, SignInMethod method, TokenSource tokenSource);

        [LoggerMessage(
            EventId = 2,
            Level = LogLevel.Warning,
            Message = "Failed to sign in with the Windows broker. Error: {ErrorCode}. The sign-in continues in the system browser.")]
        public static partial void BrokerFailed(ILogger logger, string errorCode);

        [LoggerMessage(
            EventId = 3,
            Level = LogLevel.Warning,
            Message = "Failed to save the token cache to a file. Signed-in accounts must sign in again the next time the application starts.")]
        public static partial void TokenCacheNotSaved(ILogger logger, Exception exception);

        [LoggerMessage(
            EventId = 4,
            Level = LogLevel.Warning,
            Message = "Failed to remove an account from the token cache. Error: {ErrorCode}.")]
        public static partial void AccountNotRemoved(ILogger logger, string errorCode);
    }
}
