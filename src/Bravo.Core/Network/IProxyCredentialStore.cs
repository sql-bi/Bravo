using System.Net;
using Bravo.Core.Errors;

namespace Bravo.Core.Network;

/// <summary>
/// Represents a secure storage location for the proxy credentials that the user entered.
/// </summary>
/// <remarks>
/// The store holds a single set of credentials. The application uses them for any proxy server that requires
/// authentication.
/// </remarks>
public interface IProxyCredentialStore
{
    /// <summary>
    /// Gets the stored credentials.
    /// </summary>
    /// <returns>
    /// The credentials, or <see langword="null"/> if none are stored or they can't be read.
    /// </returns>
    NetworkCredential? GetCredential();

    /// <summary>
    /// Adds the specified credentials to the store, or replaces the stored ones.
    /// </summary>
    /// <exception cref="BravoException">
    /// The credentials couldn't be stored. The error code is
    /// <see cref="ErrorCode.ProxyCredentialsStoreFailed"/>.
    /// </exception>
    void AddOrUpdate(NetworkCredential credential);

    /// <summary>
    /// Deletes the stored credentials. Does nothing if none are stored.
    /// </summary>
    /// <exception cref="BravoException">
    /// The credentials couldn't be deleted. The error code is
    /// <see cref="ErrorCode.ProxyCredentialsStoreFailed"/>.
    /// </exception>
    void Remove();
}
