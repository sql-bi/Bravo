using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Locates the Power BI service for an account: its cloud environment and the cluster that serves its tenant.
/// </summary>
public interface IServiceDiscovery
{
    /// <summary>
    /// Returns the environments of the account with <paramref name="email"/>. The request needs no sign-in.
    /// </summary>
    /// <returns>
    /// The environments, usually one. Empty if the service knows no environment for the account.
    /// </returns>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.ServiceRequestFailed"/>: the service returned an unexpected status or body.
    /// A <see cref="Network.NetworkFailure"/> error code: the request didn't reach the service.
    /// </exception>
    Task<IReadOnlyList<ServiceEnvironment>> DiscoverEnvironmentsAsync(string email, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the address of the cluster that serves the signed-in account's tenant in
    /// <paramref name="environment"/>.
    /// </summary>
    /// <exception cref="BravoException">The same errors as <see cref="DiscoverEnvironmentsAsync"/>.</exception>
    Task<Uri> GetClusterAddressAsync(
        ServiceEnvironment environment,
        ServiceAccessToken accessToken,
        CancellationToken cancellationToken);
}
