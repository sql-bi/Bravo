using System.Net;

namespace Bravo.Core.Network;

/// <summary>
/// The one set of credentials that the user entered, for whichever proxy server asks for them.
/// </summary>
public interface IProxyCredentialStore
{
    /// <summary>
    /// The credentials, or <see langword="null"/> when none are kept or they cannot be read.
    /// </summary>
    NetworkCredential? Read();

    /// <exception cref="Errors.BravoException">
    /// <see cref="Errors.ErrorCode.ProxyCredentialsStoreFailed"/>: they could not be kept.
    /// </exception>
    void Write(NetworkCredential credential);

    /// <summary>
    /// With no credentials kept it does nothing.
    /// </summary>
    /// <exception cref="Errors.BravoException">
    /// <see cref="Errors.ErrorCode.ProxyCredentialsStoreFailed"/>: they could not be forgotten.
    /// </exception>
    void Delete();
}
