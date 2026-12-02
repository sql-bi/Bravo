using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security.Credentials;

namespace Bravo.Platform.Windows.Interop;

/// <summary>
/// Reads, writes and deletes generic credentials of the Windows Credential Manager: a user name and a secret
/// stored under a target name.
/// </summary>
/// <remarks>
/// The secret is a string, stored as UTF-16 without a null terminator.
/// </remarks>
internal static class CredentialStoreInterop
{
    /// <returns><see langword="null"/> if no credential has the target name.</returns>
    /// <exception cref="Win32Exception">Windows could not read the credential.</exception>
    public static unsafe (string UserName, string Secret)? ReadGeneric(string targetName)
    {
        var isRead = PInvoke.CredRead(targetName, CRED_TYPE.CRED_TYPE_GENERIC, out var handle);
        var error = Marshal.GetLastPInvokeError();
        using (handle)
        {
            if (!isRead)
            {
                if (error == (int)WIN32_ERROR.ERROR_NOT_FOUND)
                {
                    return null;
                }

                throw new Win32Exception(error);
            }

            using var lease = handle.Lease();

            return CopyAndClear(lease.Value);
        }
    }

    /// <summary>
    /// Copies the user name and the secret out of the buffer that Windows returned, then zeroes the secret in
    /// that buffer.
    /// </summary>
    private static unsafe (string UserName, string Secret) CopyAndClear(CREDENTIALW* credential)
    {
        var blob = new Span<byte>(credential->CredentialBlob, (int)credential->CredentialBlobSize);
        try
        {
            var userName = credential->UserName.ToString() ?? string.Empty;
            var secret = new string(MemoryMarshal.Cast<byte, char>(blob));

            return (userName, secret);
        }
        finally
        {
            // Freed memory keeps its content until it is reused.
            CryptographicOperations.ZeroMemory(blob);
        }
    }

    /// <exception cref="Win32Exception">Windows could not save the credential.</exception>
    public static unsafe void WriteGeneric(string targetName, string userName, string secret)
    {
        fixed (char* target = targetName, user = userName, blob = secret)
        {
            var credential = new CREDENTIALW
            {
                Type = CRED_TYPE.CRED_TYPE_GENERIC,
                TargetName = target,
                UserName = user,
                CredentialBlob = (byte*)blob,
                CredentialBlobSize = (uint)(secret.Length * sizeof(char)),
                Persist = CRED_PERSIST.CRED_PERSIST_LOCAL_MACHINE,
            };

            if (!PInvoke.CredWrite(credential, 0))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
    }

    /// <summary>
    /// Does nothing if no credential has the target name.
    /// </summary>
    /// <exception cref="Win32Exception">Windows could not delete the credential.</exception>
    public static void DeleteGeneric(string targetName)
    {
        if (PInvoke.CredDelete(targetName, CRED_TYPE.CRED_TYPE_GENERIC))
        {
            return;
        }

        var error = Marshal.GetLastPInvokeError();
        if (error != (int)WIN32_ERROR.ERROR_NOT_FOUND)
        {
            throw new Win32Exception(error);
        }
    }
}
