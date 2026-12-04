using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using Microsoft.Extensions.Logging;
using Microsoft.Identity.Client;

namespace Bravo.Platform.Windows.PowerBI.Service.Entra;

/// <summary>
/// The credential of an account that signed in through the sign-in library. It keeps the client that signed the
/// account in and acquires tokens from it silently.
/// </summary>
internal sealed partial class MsalCredential(
    IPublicClientApplication client,
    IAccount account,
    ServiceEnvironment environment,
    ILogger logger) : IServiceCredential
{
    private readonly IPublicClientApplication _client = client;
    private readonly IAccount _account = account;
    private readonly ServiceEnvironment _environment = environment;
    private readonly ILogger _logger = logger;

    public Task<ServiceAccessToken> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        return AcquireTokenAsync(forceRefresh: false, cancellationToken);
    }

    public Task<ServiceAccessToken> RefreshAccessTokenAsync(CancellationToken cancellationToken)
    {
        return AcquireTokenAsync(forceRefresh: true, cancellationToken);
    }

    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        try
        {
            // Remove every account from the token cache, as 1.0.x does. The application has one account at a
            // time, and after a sign-out no account may sign in silently.
            foreach (var cachedAccount in await _client.GetAccountsAsync().ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await _client.RemoveAsync(cachedAccount).ConfigureAwait(false);
            }
        }
        catch (MsalException exception)
        {
            // The host has already ended the session. Log only the error code: the exception text can name the
            // account.
            LogAccountNotRemoved(exception.ErrorCode);
        }
    }

    private async Task<ServiceAccessToken> AcquireTokenAsync(bool forceRefresh, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _client
                .AcquireTokenSilent([_environment.Scope], _account)
                .WithForceRefresh(forceRefresh)
                .ExecuteAsync(cancellationToken)
                .ConfigureAwait(false);

            return new ServiceAccessToken(result.AccessToken, result.ExpiresOn);
        }
        catch (MsalUiRequiredException)
        {
            // A credential never shows a window. The web UI responds to this error with its sign-in dialog.
            throw new BravoException(
                ErrorCode.SignInRequired, "The account's access token cannot be refreshed until the user signs in again.");
        }
        catch (Exception exception) when (exception is MsalException or HttpRequestException)
        {
            throw MsalErrorMapper.ToBravoException(exception, _environment.Authority);
        }
    }
}
