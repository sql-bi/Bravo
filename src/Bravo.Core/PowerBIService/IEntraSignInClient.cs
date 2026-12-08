using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBIService;

/// <summary>
/// Signs accounts in to Microsoft Entra ID for the Power BI service.
/// </summary>
public interface IEntraSignInClient
{
    /// <summary>
    /// Signs the account in with the tokens that an earlier sign-in cached, without showing a window.
    /// </summary>
    /// <param name="environment">The environment that the account signs in to.</param>
    /// <param name="loginHint">The email address of the account.</param>
    /// <param name="method">
    /// The method that the account signs in with in a window. With <see cref="SignInMethod.Broker"/>, the tokens
    /// that either method cached can sign the account in.
    /// </param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>
    /// The credential, or <see langword="null"/> if the account can't sign in without a window.
    /// </returns>
    /// <exception cref="BravoException">
    /// The sign-in failed. The error code is <see cref="ErrorCode.SignInFailed"/> if the sign-in library can't use
    /// the environment or a request failed for a reason that has no network error code, or a network error code if
    /// a request didn't reach Microsoft Entra ID.
    /// </exception>
    Task<IPowerBICredential?> SignInSilentlyAsync(
        PowerBIEnvironment environment,
        string loginHint,
        SignInMethod method,
        CancellationToken cancellationToken);

    /// <summary>
    /// Signs the account in without a window if the tokens that an earlier sign-in cached are still valid, and
    /// otherwise in the window of the specified method.
    /// </summary>
    /// <remarks>
    /// The window suggests <paramref name="loginHint"/>, but the user can choose another account. Canceling
    /// <paramref name="cancellationToken"/> requests a stop, but the task might complete only when the user closes
    /// the window.
    /// </remarks>
    /// <param name="environment">The environment that the account signs in to.</param>
    /// <param name="loginHint">The email address of the account.</param>
    /// <param name="method">The method that shows the window.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>
    /// The credential, or <see langword="null"/> if the user closed the window without signing in.
    /// </returns>
    /// <exception cref="BravoException">
    /// The sign-in failed. The error code is <see cref="ErrorCode.SignInFailed"/> if Microsoft Entra ID or the
    /// Windows broker rejected the sign-in, the sign-in library can't use the environment, or the sign-in page
    /// couldn't be opened, or a network error code if a request didn't reach Microsoft Entra ID.
    /// </exception>
    Task<IPowerBICredential?> SignInAsync(
        PowerBIEnvironment environment,
        string loginHint,
        SignInMethod method,
        CancellationToken cancellationToken);

    /// <summary>
    /// Removes every account that the token cache holds for the environment, so that no account can sign in
    /// without a window.
    /// </summary>
    /// <remarks>
    /// If an account can't be removed, the error code is logged, and no exception is thrown.
    /// </remarks>
    /// <param name="environment">The environment of the accounts.</param>
    /// <param name="method">The method that accounts sign in with in a window.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task SignOutAsync(PowerBIEnvironment environment, SignInMethod method, CancellationToken cancellationToken);
}
