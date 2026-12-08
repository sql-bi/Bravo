using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBIService;

/// <summary>
/// Provides access tokens for the Power BI service on behalf of a signed-in account.
/// </summary>
/// <remarks>
/// No member shows a sign-in window, so code that holds a credential can never show one. Only
/// <see cref="PowerBISignInManager.SignInAsync"/> does.
/// </remarks>
public interface IPowerBICredential
{
    /// <summary>
    /// Gets the account that the credential acquires tokens for.
    /// </summary>
    SignedInAccount Account { get; }

    /// <summary>
    /// Returns a valid access token: the cached one, or a new one that is acquired without user interaction.
    /// </summary>
    /// <exception cref="BravoException">
    /// The token couldn't be acquired. The error code is <see cref="ErrorCode.SignInRequired"/> if the account
    /// must sign in again, <see cref="ErrorCode.SignInFailed"/> if Microsoft Entra ID rejected the request, or a
    /// network error code if the request didn't reach Microsoft Entra ID.
    /// </exception>
    Task<PowerBIAccessToken> GetAccessTokenAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Returns a new access token that is acquired without user interaction, even if the cached one is still valid.
    /// </summary>
    /// <remarks>
    /// The Analysis Services client library asks for a new token shortly before the token of an open connection
    /// expires.
    /// </remarks>
    /// <exception cref="BravoException">
    /// The token couldn't be acquired. The error codes are those of <see cref="GetAccessTokenAsync"/>.
    /// </exception>
    Task<PowerBIAccessToken> RefreshAccessTokenAsync(CancellationToken cancellationToken);
}
