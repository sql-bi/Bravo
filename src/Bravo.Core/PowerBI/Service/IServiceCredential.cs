using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBI.Service;

// No member shows a sign-in window, so code that holds a credential can't open one. Only ServiceSignIn requests
// an interactive sign-in, through IEntraSignInClient.
/// <summary>
/// Provides Power BI access tokens for the signed-in account.
/// </summary>
public interface IServiceCredential
{
    /// <summary>
    /// Returns a valid access token: the cached one, or a new one acquired silently.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.SignInRequired"/>: the token can't be refreshed without user interaction.
    /// <see cref="ErrorCode.SignInFailed"/>: Microsoft Entra ID rejected the request for another reason.
    /// A <see cref="Network.NetworkFailure"/> error code: the request didn't reach Microsoft Entra ID.
    /// </exception>
    Task<ServiceAccessToken> GetAccessTokenAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Returns a new access token, even if the cached one is still valid.
    /// </summary>
    /// <remarks>
    /// The Analysis Services client library calls this shortly before the token of an open connection expires.
    /// </remarks>
    /// <exception cref="BravoException">The same errors as <see cref="GetAccessTokenAsync"/>.</exception>
    Task<ServiceAccessToken> RefreshAccessTokenAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Removes the account and its tokens from the token cache.
    /// </summary>
    /// <remarks>
    /// A cache that can't be updated isn't an error: the host ends the session anyway.
    /// </remarks>
    Task SignOutAsync(CancellationToken cancellationToken);
}
