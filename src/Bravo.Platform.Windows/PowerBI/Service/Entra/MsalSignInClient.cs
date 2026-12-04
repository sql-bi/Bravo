using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Browser;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using Microsoft.Extensions.Logging;
using Microsoft.Identity.Client;

namespace Bravo.Platform.Windows.PowerBI.Service.Entra;

// Only the code in this folder references the sign-in library, Microsoft.Identity.Client (MSAL). This class makes
// no sign-in decisions: ServiceSignIn decides which methods to try, in which order, and for how long, and
// MsalErrorMapper decides what a failure means.
/// <summary>
/// Signs an account in to Microsoft Entra ID with the Microsoft Authentication Library, through the Windows
/// broker or the system browser.
/// </summary>
public sealed partial class MsalSignInClient : IEntraSignInClient
{
    private readonly MsalClientFactory _clientFactory;
    private readonly IParentWindowProvider _parentWindow;
    private readonly IBrowserLauncher _browser;
    private readonly ILogger<MsalSignInClient> _logger;

    /// <param name="httpClient">
    /// The client for the library's requests to Microsoft Entra ID, created with <c>IHttpClientFactory</c>.
    /// </param>
    /// <param name="parentWindow">Provides the window that owns the broker's sign-in window.</param>
    /// <param name="browser">Opens the sign-in page in the system browser.</param>
    /// <param name="options">The token cache location and the sign-in window title.</param>
    /// <param name="loggerFactory">Creates the sign-in loggers.</param>
    public MsalSignInClient(
        HttpClient httpClient,
        IParentWindowProvider parentWindow,
        IBrowserLauncher browser,
        EntraClientOptions options,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(loggerFactory);

        var tokenCache = new MsalTokenCache(options, loggerFactory.CreateLogger<MsalTokenCache>());
        _clientFactory = new MsalClientFactory(new MsalHttpClientFactory(httpClient), tokenCache, options);
        _parentWindow = parentWindow;
        _browser = browser;
        _logger = loggerFactory.CreateLogger<MsalSignInClient>();
    }

    public async Task<SignInAttempt> SignInSilentlyAsync(
        ServiceEnvironment environment,
        string userPrincipalName,
        SignInMethod method,
        CancellationToken cancellationToken)
    {
        var client = await _clientFactory.CreateAsync(environment, method).ConfigureAwait(false);
        try
        {
            // Looks up the account that an earlier sign-in left in the token cache under this name. With the
            // broker, Windows refreshes its tokens.
            var result = await client
                .AcquireTokenSilent([environment.Scope], userPrincipalName)
                .ExecuteAsync(cancellationToken)
                .ConfigureAwait(false);

            return CreateSucceededAttempt(client, result, environment, method);
        }
        catch (MsalException exception) when (MsalErrorMapper.ToSignInAttempt(exception, method, isInteractive: false) is { } attempt)
        {
            return attempt;
        }
        catch (Exception exception) when (exception is MsalException or HttpRequestException)
        {
            throw MsalErrorMapper.ToBravoException(exception, environment.Authority);
        }
    }

    public async Task<SignInAttempt> SignInInteractivelyAsync(
        ServiceEnvironment environment,
        string userPrincipalName,
        SignInMethod method,
        string? claims,
        CancellationToken cancellationToken)
    {
        // The broker requires a parent window, so that its sign-in window doesn't open behind the application:
        // https://learn.microsoft.com/entra/msal/dotnet/acquiring-tokens/desktop-mobile/wam#parent-window-handles
        if (await _parentWindow.GetWindowHandleAsync(cancellationToken).ConfigureAwait(false) is not { } windowHandle)
        {
            throw new BravoException(ErrorCode.SignInFailed, "The application has no window to show the sign-in in.");
        }

        var client = await _clientFactory.CreateAsync(environment, method).ConfigureAwait(false);
        var request = client
            .AcquireTokenInteractive([environment.Scope])
            .WithLoginHint(userPrincipalName)

            // As in 1.0.x: the user always picks the account, even if the browser remembers one, and only work or
            // school accounts are offered ("msafed=0").
            .WithPrompt(Prompt.SelectAccount)
            .WithExtraQueryParameters(new Dictionary<string, (string Value, bool IncludeInCacheKey)> { ["msafed"] = ("0", false) })
            .WithParentActivityOrWindow(windowHandle)
            .WithUseEmbeddedWebView(false)
            .WithSystemWebViewOptions(new SystemWebViewOptions { OpenBrowserAsync = address => OpenSignInPageAsync(address, environment) });
        if (claims is not null)
        {
            request = request.WithClaims(claims);
        }

        try
        {
            // The call doesn't need the UI thread. It runs on the request's thread, so the application window
            // stays responsive while the sign-in window is open.
            var result = await request.ExecuteAsync(cancellationToken).ConfigureAwait(false);

            return CreateSucceededAttempt(client, result, environment, method);
        }
        catch (MsalException exception) when (MsalErrorMapper.ToSignInAttempt(exception, method, isInteractive: true) is { } attempt)
        {
            if (attempt.Outcome == SignInOutcome.BrokerFailed)
            {
                LogBrokerFailed(attempt.FailureDetail);
            }

            return attempt;
        }
        catch (Exception exception) when (exception is MsalException or HttpRequestException)
        {
            throw MsalErrorMapper.ToBravoException(exception, environment.Authority);
        }
    }

    private Task OpenSignInPageAsync(Uri address, ServiceEnvironment environment)
    {
        try
        {
            _browser.OpenSignInPage(address, environment.Authority);
        }
        catch (ArgumentException)
        {
            throw new BravoException(
                ErrorCode.SignInFailed,
                $"The sign-in page is on the host {address.Host}, which is not an allowed sign-in site.");
        }

        return Task.CompletedTask;
    }

    private SignInAttempt CreateSucceededAttempt(
        IPublicClientApplication client,
        AuthenticationResult result,
        ServiceEnvironment environment,
        SignInMethod method)
    {
        LogSignedIn(method, result.AuthenticationResultMetadata.TokenSource);

        var account = new SignedInAccount
        {
            Id = result.Account.HomeAccountId?.Identifier ?? result.UniqueId,
            UserPrincipalName = result.Account.Username,
            DisplayName = result.ClaimsPrincipal?.FindFirst("name")?.Value,
        };

        return SignInAttempt.Succeeded(new MsalCredential(client, result.Account, environment, _logger), account);
    }
}
