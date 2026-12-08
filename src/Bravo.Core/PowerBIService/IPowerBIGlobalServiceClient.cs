using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBIService;

/// <summary>
/// Sends requests to the global endpoint of the Power BI service, such as <c>https://api.powerbi.com/</c>, which
/// knows the environments of an account and the cluster that serves its tenant.
/// </summary>
public interface IPowerBIGlobalServiceClient
{
    /// <summary>
    /// Returns the environments of the account with the specified email address.
    /// </summary>
    /// <returns>
    /// The environments that the account can sign in to: usually one, more for an account that belongs to several
    /// clouds, and none if the service doesn't know the account.
    /// </returns>
    /// <exception cref="BravoException">
    /// The environments couldn't be read. The error code is <see cref="ErrorCode.ServiceRequestFailed"/> if the
    /// service returned an unexpected response or the address configured for this computer can't be used, or a
    /// network error code if the request didn't reach the service.
    /// </exception>
    Task<IReadOnlyList<PowerBIEnvironment>> DiscoverEnvironmentsAsync(string email, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the base address of the Power BI cluster that serves the tenant of the account that the access
    /// token belongs to.
    /// </summary>
    /// <exception cref="BravoException">
    /// The address couldn't be read. The error code is <see cref="ErrorCode.ServiceRequestFailed"/> if the service
    /// returned an unexpected response, or a network error code if the request didn't reach the service.
    /// </exception>
    Task<Uri> GetClusterAddressAsync(
        PowerBIEnvironment environment,
        PowerBIAccessToken accessToken,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns the picture of the signed-in account as a <c>data:</c> URL.
    /// </summary>
    /// <returns>
    /// The URL of a JPEG, PNG, GIF, or BMP image, or <see langword="null"/> if the account has no picture or the
    /// service returned something else.
    /// </returns>
    /// <exception cref="BravoException">
    /// The picture couldn't be requested. The error code is one of those of
    /// <see cref="IPowerBICredential.GetAccessTokenAsync"/>, <see cref="ErrorCode.ServiceRequestFailed"/>, or a
    /// network error code.
    /// </exception>
    Task<string?> GetAccountPictureAsync(PowerBIProfile profile, CancellationToken cancellationToken);
}
