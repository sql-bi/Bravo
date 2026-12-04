using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Signs an account in to Microsoft Entra ID for the Power BI service of an environment.
/// </summary>
public interface IEntraSignInClient
{
    /// <summary>
    /// Signs the account in silently, using tokens that an earlier sign-in left in the token cache or in Windows.
    /// </summary>
    /// <returns>
    /// An attempt with <see cref="SignInOutcome.Succeeded"/>, or with
    /// <see cref="SignInOutcome.InteractionRequired"/> if <paramref name="method"/> can't sign the account in
    /// without user interaction.
    /// </returns>
    /// <exception cref="BravoException">
    /// A <see cref="Network.NetworkFailure"/> error code: the request didn't reach Microsoft Entra ID.
    /// </exception>
    Task<SignInAttempt> SignInSilentlyAsync(
        ServiceEnvironment environment,
        string userPrincipalName,
        SignInMethod method,
        CancellationToken cancellationToken);

    /// <summary>
    /// Shows the sign-in window for <paramref name="method"/> and waits until the user signs in or closes it.
    /// </summary>
    /// <remarks>
    /// The window suggests the account <paramref name="userPrincipalName"/>, but the user can pick another one.
    /// <paramref name="claims"/> is the claims challenge from a silent attempt, or <see langword="null"/>.
    /// Canceling <paramref name="cancellationToken"/> requests a stop, but the task may complete only when the
    /// user closes the window. Callers that can't wait that long must stop awaiting on their own.
    /// </remarks>
    /// <returns>
    /// An attempt with <see cref="SignInOutcome.Succeeded"/>, <see cref="SignInOutcome.Canceled"/> or, for the
    /// broker only, <see cref="SignInOutcome.BrokerFailed"/>.
    /// </returns>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.SignInFailed"/>: Microsoft Entra ID rejected the sign-in, or the application has no
    /// window to parent the sign-in window to.
    /// A <see cref="Network.NetworkFailure"/> error code: the request didn't reach Microsoft Entra ID.
    /// </exception>
    Task<SignInAttempt> SignInInteractivelyAsync(
        ServiceEnvironment environment,
        string userPrincipalName,
        SignInMethod method,
        string? claims,
        CancellationToken cancellationToken);
}
