using System;

namespace Bravo.Api.Server;

/// <summary>
/// Provides the API base URL.
/// </summary>
public interface IApiAddressProvider
{
    /// <summary>
    /// Gets the API base URL, such as <c>http://127.0.0.1:52431</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The host hasn't started. Windows assigns the port when the server starts.
    /// </exception>
    Uri GetAddress();
}
