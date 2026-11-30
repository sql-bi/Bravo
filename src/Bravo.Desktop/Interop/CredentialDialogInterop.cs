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
/// The dialog box of Windows that asks for a user name and a password, and gives them back as text.
/// </summary>
internal static class CredentialDialogInterop
{
    // A user name and a password as text: the form of the blocks of a dialog box that is opened with
    // CREDUIWIN_GENERIC, as Prompt opens it.
    private const CRED_PACK_FLAGS PackFlags = CRED_PACK_FLAGS.CRED_PACK_GENERIC_CREDENTIALS;

    // The flag that 1.0.x passes: Windows opens a block that it protected for the session of the user.
    private const CRED_PACK_FLAGS UnpackFlags = CRED_PACK_FLAGS.CRED_PACK_PROTECTED_CREDENTIALS;

    /// <summary>
    /// Shows the dialog box over the window of <paramref name="ownerHandle"/>, which takes no input until the
    /// dialog box is closed, and returns then. Call it on the thread of that window. The dialog box opens with
    /// <paramref name="userName"/> in it, or with no user name when it is <see langword="null"/>.
    /// </summary>
    /// <returns>What the user entered, or <see langword="null"/> when the user cancelled.</returns>
    /// <exception cref="Win32Exception">Windows could not show the dialog box, or read what the user entered.</exception>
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
                // The block holds the password that the user typed. It is zeroed before it is freed: memory that
                // is freed keeps its content until it is used again.
                CryptographicOperations.ZeroMemory(entered);
                Marshal.FreeCoTaskMem((nint)block);
            }
        }
    }

    /// <summary>
    /// Packs a user name and a password into the block that the dialog box reads them from when it opens.
    /// </summary>
    /// <exception cref="Win32Exception">Windows could not pack the credentials.</exception>
    internal static unsafe byte[] Pack(string userName, string password)
    {
        fixed (char* userNameText = userName, passwordText = password)
        {
            // The first call, with no block, only returns the size that the block needs.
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
    /// The user name and the password of a block that the dialog box, or <see cref="Pack"/>, wrote. The user
    /// name is one text, as <see cref="CredentialUserName"/> writes it.
    /// </summary>
    /// <exception cref="Win32Exception">Windows could not read the block.</exception>
    internal static (string UserName, string Password) Unpack(ReadOnlySpan<byte> block)
    {
        // The first call, with no text to write in, only returns the length of each text, terminator included.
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

            // Windows may return the domain apart from the user name. The two are joined into one text, the form
            // that the rest of the application uses.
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
