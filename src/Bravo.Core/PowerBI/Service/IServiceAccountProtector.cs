using System.Security.Cryptography;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Encrypts the account that Bravo remembers, so that only the current user of the computer can read it.
/// </summary>
internal interface IServiceAccountProtector
{
    byte[] Protect(byte[] data);

    /// <summary>
    /// Decrypts data. Throws <see cref="CryptographicException"/> if the data is damaged or belongs to another user.
    /// </summary>
    byte[] Unprotect(byte[] data);
}
