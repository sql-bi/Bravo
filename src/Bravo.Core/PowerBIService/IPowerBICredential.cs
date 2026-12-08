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
}
