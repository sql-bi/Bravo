using System;
using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using Bravo.Core.Errors;
using Bravo.Core.Network;
using Microsoft.Extensions.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security.Credentials;

namespace Bravo.Platform.Windows.Network;

// Every released version reads and writes this format, so it must never change. A user who upgrades, or who
// runs another version as a portable copy, finds the credentials that the other version stored.
/// <summary>
/// A proxy credential store backed by Windows Credential Manager. The credentials are a single generic
/// credential. Its user name is one string, which includes the domain if there is one, and its password is
/// stored as UTF-16 characters without a null terminator.
/// </summary>
public sealed partial class WindowsProxyCredentialStore : IProxyCredentialStore
{
    private readonly string _targetName;
    private readonly ILogger<WindowsProxyCredentialStore> _logger;
    private readonly Func<string, StoredCredential?> _readCredential;

    // The Windows error code of the last read if it failed, or 0 if it succeeded.
    private int _lastReadError;

    public WindowsProxyCredentialStore(
        WindowsProxyCredentialStoreOptions options,
        ILogger<WindowsProxyCredentialStore> logger)
        : this(options, logger, ReadCredential)
    {
    }

    // A read of Windows Credential Manager can't be made to fail, so a test passes a function that stands in
    // for ReadCredential.
    internal WindowsProxyCredentialStore(
        WindowsProxyCredentialStoreOptions options,
        ILogger<WindowsProxyCredentialStore> logger,
        Func<string, StoredCredential?> readCredential)
    {
        ArgumentNullException.ThrowIfNull(options);

        _targetName = options.TargetName;
        _logger = logger;
        _readCredential = readCredential;
    }

    public NetworkCredential? GetCredential()
    {
        StoredCredential? stored;
        try
        {
            stored = _readCredential(_targetName);
        }
        catch (Win32Exception exception)
        {
            // Don't throw. This method is called while a request authenticates to a proxy server, and the
            // request continues without the credentials. It's called for every authentication challenge, so
            // a failure is logged only if the previous read didn't fail with the same error.
            if (Interlocked.Exchange(ref _lastReadError, exception.NativeErrorCode) != exception.NativeErrorCode)
            {
                Log.ReadFailed(_logger, exception, _targetName);
            }

            return null;
        }

        Volatile.Write(ref _lastReadError, 0);

        return stored is { } credential ? CredentialUserName.ToCredential(credential.UserName, credential.Password) : null;
    }

    public unsafe void AddOrUpdate(NetworkCredential credential)
    {
        ArgumentNullException.ThrowIfNull(credential);

        var userName = CredentialUserName.FromCredential(credential);
        var password = credential.Password;
        fixed (char* targetNamePointer = _targetName, userNamePointer = userName, passwordPointer = password)
        {
            var stored = new CREDENTIALW
            {
                Type = CRED_TYPE.CRED_TYPE_GENERIC,
                TargetName = targetNamePointer,
                UserName = userNamePointer,
                CredentialBlob = (byte*)passwordPointer,
                CredentialBlobSize = (uint)(password.Length * sizeof(char)),
                Persist = CRED_PERSIST.CRED_PERSIST_LOCAL_MACHINE,
            };

            if (!PInvoke.CredWrite(stored, 0))
            {
                throw new BravoException(
                    ErrorCode.ProxyCredentialsStoreFailed,
                    "Windows Credential Manager couldn't save the proxy credentials.",
                    new Win32Exception(Marshal.GetLastPInvokeError()));
            }
        }
    }

    public void Remove()
    {
        if (PInvoke.CredDelete(_targetName, CRED_TYPE.CRED_TYPE_GENERIC))
        {
            return;
        }

        var error = Marshal.GetLastPInvokeError();
        if (error != (int)WIN32_ERROR.ERROR_NOT_FOUND)
        {
            throw new BravoException(
                ErrorCode.ProxyCredentialsStoreFailed,
                "Windows Credential Manager couldn't delete the proxy credentials.",
                new Win32Exception(error));
        }
    }

    /// <summary>
    /// Reads a generic credential exactly as it's stored.
    /// </summary>
    /// <returns><see langword="null"/> if no credential has the specified target name.</returns>
    /// <exception cref="Win32Exception">Windows couldn't read the credential.</exception>
    internal static unsafe StoredCredential? ReadCredential(string targetName)
    {
        var isRead = PInvoke.CredRead(targetName, CRED_TYPE.CRED_TYPE_GENERIC, out var handle);
        var error = Marshal.GetLastPInvokeError();
        using (handle)
        {
            if (!isRead)
            {
                return error == (int)WIN32_ERROR.ERROR_NOT_FOUND ? null : throw new Win32Exception(error);
            }

            using var lease = handle.Lease();

            return CopyAndClear(lease.Value);
        }
    }

    // Copies the credential out of the buffer that Windows returned, and then clears the password in that
    // buffer. Freed memory keeps its content until it's reused.
    private static unsafe StoredCredential CopyAndClear(CREDENTIALW* credential)
    {
        var blob = new Span<byte>(credential->CredentialBlob, (int)credential->CredentialBlobSize);
        try
        {
            var userName = credential->UserName.ToString() ?? string.Empty;
            var password = new string(MemoryMarshal.Cast<byte, char>(blob));

            return new StoredCredential(userName, password, credential->Persist);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(blob);
        }
    }

    /// <summary>
    /// A generic credential as Windows Credential Manager stores it.
    /// </summary>
    /// <param name="UserName">The user name, which includes the domain if there is one.</param>
    /// <param name="Password">The password.</param>
    /// <param name="Persist">Where Windows keeps the credential, and for how long.</param>
    internal readonly record struct StoredCredential(string UserName, string Password, CRED_PERSIST Persist);

    private static partial class Log
    {
        [LoggerMessage(
            EventId = 1,
            Level = LogLevel.Warning,
            Message = "Failed to read the proxy credentials '{TargetName}' from Windows Credential Manager. Requests continue without them.")]
        public static partial void ReadFailed(ILogger logger, Exception exception, string targetName);
    }
}
