using System;

namespace Bravo.Api.Server;

/// <summary>
/// Provides the base URL of the API.
/// </summary>
/// <remarks>
/// Windows assigns the port when Kestrel starts, so the URL is available only after the host has started.
/// </remarks>
public interface IApiAddressProvider
{
    /// <summary>
    /// Returns the base URL of the API: the <c>http</c> scheme, the loopback address and the port, such as
    /// <c>http://127.0.0.1:52431</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The host has not started.</exception>
    Uri GetAddress();
}
