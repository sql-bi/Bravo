using System;
using Bravo.Core.Errors;

namespace Bravo.Platform.Windows.PowerBI.Service;

/// <summary>
/// The Power BI service address that discovery requests are sent to.
/// </summary>
internal static class ServiceDiscoveryAddress
{
    // The commercial cloud's service responds for accounts of every cloud.
    private static readonly Uri s_default = new("https://api.powerbi.com/");

    /// <summary>
    /// Returns <paramref name="configured"/>, the address that an administrator configured for the computer, or
    /// the commercial cloud's address if none is configured.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.ServiceRequestFailed"/>: <paramref name="configured"/> isn't an absolute
    /// <c>https</c> address.
    /// </exception>
    public static Uri Resolve(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return s_default;
        }

        // Don't fall back to the commercial cloud when the configured address is unusable. An organization
        // configures one precisely so that its computers never contact the commercial cloud.
        if (ServiceRequest.ParseHttpsUri(configured.Trim()) is not { } address)
        {
            throw new BravoException(
                ErrorCode.ServiceRequestFailed,
                "The Power BI service address configured for this computer, PowerBIDiscoveryUrl, is not an https "
                + "address.");
        }

        // With a trailing slash, a relative address is appended to the path instead of replacing its last
        // segment.
        return address.AbsoluteUri.EndsWith('/') ? address : new Uri(address.AbsoluteUri + "/");
    }
}
