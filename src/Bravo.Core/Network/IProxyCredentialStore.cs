using System.Net;

namespace Bravo.Core.Network;

/// <summary>
/// Stores the single set of proxy credentials that the user entered.
/// </summary>
/// <remarks>
/// The same credentials are used for any proxy that requests authentication.
/// </remarks>
public interface IProxyCredentialStore
{
    /// <summary>
    /// Returns the stored credentials, or <see langword="null"/> if there are none or they cannot be read.
    /// </summary>
    NetworkCredential? Read();

    /// <exception cref="Errors.BravoException">
    /// <see cref="Errors.ErrorCode.ProxyCredentialsStoreFailed"/>: the credentials could not be saved.
    /// </exception>
    void Write(NetworkCredential credential);

    /// <summary>
    /// Does nothing if no credentials are stored.
    /// </summary>
    /// <exception cref="Errors.BravoException">
    /// <see cref="Errors.ErrorCode.ProxyCredentialsStoreFailed"/>: the credentials could not be deleted.
    /// </exception>
    void Delete();
}
