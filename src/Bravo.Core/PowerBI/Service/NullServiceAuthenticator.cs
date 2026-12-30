using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// An implementation of <see cref="IServiceAuthenticator"/> that never signs in. Use it where Bravo has no window.
/// </summary>
internal sealed class NullServiceAuthenticator : IServiceAuthenticator
{
    public Task<Result<ServiceAuthentication>> AuthenticateSilentlyAsync(
        ServiceAuthenticationRequest request,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<Result<ServiceAuthentication>>(ServiceErrors.SignInRequired);
    }

    public Task<Result<ServiceAuthentication>> AuthenticateAsync(
        ServiceAuthenticationRequest request,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<Result<ServiceAuthentication>>(ServiceErrors.SignInRequired);
    }
}
