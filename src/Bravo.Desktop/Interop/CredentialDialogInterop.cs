using System;
using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Bravo.Core.Network;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security.Credentials;

namespace Bravo.Desktop.Interop;

/// <summary>
/// The Windows credential dialog (CredUI), which prompts for a user name and a password and returns them as
/// strings.
/// </summary>
internal static class CredentialDialogInterop
{
    // Packs the user name and the password as plain strings: the buffer format of a dialog that is opened with
    // CREDUIWIN_GENERIC, as Prompt opens it.
    private const CRED_PACK_FLAGS PackFlags = CRED_PACK_FLAGS.CRED_PACK_GENERIC_CREDENTIALS;

    // The flag that 1.0.x passes: Windows decrypts the credentials in the buffer if they are protected.
    private const CRED_PACK_FLAGS UnpackFlags = CRED_PACK_FLAGS.CRED_PACK_PROTECTED_CREDENTIALS;

    /// <summary>
    /// Shows the dialog as a modal dialog of the window <paramref name="ownerHandle"/> and returns when the user
    /// closes it.
    /// </summary>
    /// <remarks>
    /// Call it on the UI thread of that window. The dialog is pre-filled with <paramref name="userName"/>, or has
    /// an empty user name when it is <see langword="null"/>.
    /// </remarks>
    /// <returns>The credentials that the user entered, or <see langword="null"/> if the user cancelled.</returns>
    /// <exception cref="Win32Exception">Windows could not show the dialog or unpack what the user entered.</exception>
    public static unsafe (string UserName, string Password)? Prompt(nint ownerHandle, string caption, string message, string? userName)
    {
        var shown = userName is null ? [] : Pack(userName, password: string.Empty);

        fixed (char* captionText = caption, messageText = message)
        {
            var info = new CREDUI_INFOW
            {
                cbSize = (uint)sizeof(CREDUI_INFOW),
                hwndParent = (HWND)ownerHandle,
                pszCaptionText = captionText,
                pszMessageText = messageText,
            };
            uint package = 0;

            var result = PInvoke.CredUIPromptForWindowsCredentials(
                info,
                dwAuthError: 0,
                ref package,
                shown,
                out var block,
                out var blockSize,
                CREDUIWIN_FLAGS.CREDUIWIN_GENERIC);

            var entered = new Span<byte>(block, (int)blockSize);
            try
            {
                return (WIN32_ERROR)result switch
                {
                    WIN32_ERROR.ERROR_SUCCESS => Unpack(entered),
                    WIN32_ERROR.ERROR_CANCELLED => null,
                    _ => throw new Win32Exception((int)result),
                };
            }
            finally
            {
                // The buffer holds the password that the user typed. Zero it before freeing it: freed memory keeps
                // its content until it is reused.
                CryptographicOperations.ZeroMemory(entered);
                Marshal.FreeCoTaskMem((nint)block);
            }
        }
    }

    /// <summary>
    /// Packs a user name and a password into the input buffer that pre-fills the dialog.
    /// </summary>
    /// <exception cref="Win32Exception">Windows could not pack the credentials.</exception>
    internal static unsafe byte[] Pack(string userName, string password)
    {
        fixed (char* userNameText = userName, passwordText = password)
        {
            // The first call, without a buffer, only returns the required buffer size.
            uint size = 0;
            _ = PInvoke.CredPackAuthenticationBuffer(PackFlags, userNameText, passwordText, default, ref size);

            var block = new byte[size];
            if (!PInvoke.CredPackAuthenticationBuffer(PackFlags, userNameText, passwordText, block, ref size))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            return block;
        }
    }

    /// <summary>
    /// Unpacks the user name and the password from a buffer that the dialog or <see cref="Pack"/> produced.
    /// </summary>
    /// <remarks>
    /// The user name is a single string in the format of <see cref="CredentialUserName"/>.
    /// </remarks>
    /// <exception cref="Win32Exception">Windows could not unpack the buffer.</exception>
    internal static (string UserName, string Password) Unpack(ReadOnlySpan<byte> block)
    {
        // The first call, without output buffers, only returns the length of each string, including its null
        // terminator.
        uint userNameLength = 0;
        uint domainLength = 0;
        uint passwordLength = 0;
        _ = PInvoke.CredUnPackAuthenticationBuffer(
            UnpackFlags, block, default, ref userNameLength, default, ref domainLength, default, ref passwordLength);

        var userName = new char[userNameLength];
        var domain = new char[domainLength];
        var password = new char[passwordLength];
        try
        {
            var isRead = PInvoke.CredUnPackAuthenticationBuffer(
                UnpackFlags, block, userName, ref userNameLength, domain, ref domainLength, password, ref passwordLength);
            if (!isRead)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            // Windows may return the domain separately from the user name. Join them into the single string that
            // the rest of the application uses.
            var entered = new NetworkCredential(ToText(userName), string.Empty, ToText(domain));

            return (CredentialUserName.FromCredential(entered), ToText(password));
        }
        finally
        {
            Array.Clear(password);
        }
    }

    private static string ToText(ReadOnlySpan<char> terminated)
    {
        var end = terminated.IndexOf('\0');

        return new string(end < 0 ? terminated : terminated[..end]);
    }
}
