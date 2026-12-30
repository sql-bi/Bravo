using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Authenticates the user with Microsoft's sign-in service.
/// </summary>
internal interface IServiceAuthenticator
{
    /// <summary>
    /// Authenticates the user without showing anything. Returns <see cref="ServiceErrors.SignInRequired"/> if the user
    /// has to do something.
    /// </summary>
    Task<Result<ServiceAuthentication>> AuthenticateSilentlyAsync(
        ServiceAuthenticationRequest request,
        CancellationToken cancellationToken);

    /// <summary>
    /// Authenticates the user, and asks them to sign in only if it's necessary. Returns
    /// <see cref="ServiceErrors.SignInCanceled"/> if the user cancels.
    /// </summary>
    Task<Result<ServiceAuthentication>> AuthenticateAsync(
        ServiceAuthenticationRequest request,
        CancellationToken cancellationToken);
}
