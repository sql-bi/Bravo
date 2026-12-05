using System;
using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Network;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security.Credentials;

namespace Bravo.Desktop.Network;

/// <summary>
/// Prompts for the proxy credentials with the Windows credential dialog, which the main form owns.
/// </summary>
internal sealed class ProxyCredentialPrompt : IProxyCredentialPrompt
{
    // The dialog shows these texts in English, whatever the web UI language is.
    private const string Caption = "Proxy credentials";
    private const string Message = "Enter the user name and password for the proxy server.";

    // The dialog is opened with CREDUIWIN_GENERIC, so its buffers hold the user name and the password as plain
    // strings.
    private const CRED_PACK_FLAGS PackFlags = CRED_PACK_FLAGS.CRED_PACK_GENERIC_CREDENTIALS;

    // With this flag, Windows decrypts the credentials in the buffer if they're protected.
    private const CRED_PACK_FLAGS UnpackFlags = CRED_PACK_FLAGS.CRED_PACK_PROTECTED_CREDENTIALS;

    private readonly MainFormDispatcher _dispatcher;
    private readonly Func<nint, string?, (string UserName, string Password)?> _showDialog;
    private readonly Lock _lock = new();

    // The prompt whose dialog is open, or the last prompt that completed.
    private Task<NetworkCredential?>? _prompt;

    public ProxyCredentialPrompt(MainFormDispatcher dispatcher)
        : this(dispatcher, ShowDialog)
    {
    }

    // The Windows dialog can't be automated, so a test passes a function that stands in for it. The function
    // takes the owner window handle and the user name to show at first, and it returns null if the user
    // cancels.
    internal ProxyCredentialPrompt(
        MainFormDispatcher dispatcher,
        Func<nint, string?, (string UserName, string Password)?> showDialog)
    {
        _dispatcher = dispatcher;
        _showDialog = showDialog;
    }

    public Task<NetworkCredential?> PromptForCredentialsAsync(string? userName, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<NetworkCredential?>(cancellationToken);
        }

        lock (_lock)
        {
            // Show one dialog at a time. A call that is made while the dialog is open gets the result of that
            // dialog.
            if (_prompt is null || _prompt.IsCompleted)
            {
                _prompt = PromptAsync(userName);
            }

            return _prompt;
        }
    }

    /// <summary>
    /// Packs a user name and a password into the authentication buffer that the dialog takes as input.
    /// </summary>
    /// <exception cref="Win32Exception">Windows couldn't pack the credentials.</exception>
    internal static unsafe byte[] PackAuthenticationBuffer(string userName, string password)
    {
        fixed (char* userNamePointer = userName, passwordPointer = password)
        {
            // The first call has no buffer, so it only returns the required size.
            uint size = 0;
            _ = PInvoke.CredPackAuthenticationBuffer(PackFlags, userNamePointer, passwordPointer, default, ref size);

            var buffer = new byte[size];
            if (!PInvoke.CredPackAuthenticationBuffer(PackFlags, userNamePointer, passwordPointer, buffer, ref size))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            return buffer;
        }
    }

    /// <summary>
    /// Unpacks the user name and the password from an authentication buffer that the dialog or
    /// <see cref="PackAuthenticationBuffer"/> produced.
    /// </summary>
    /// <returns>
    /// The user name, in the format of <see cref="CredentialUserName"/>, and the password.
    /// </returns>
    /// <exception cref="Win32Exception">Windows couldn't unpack the buffer.</exception>
    internal static (string UserName, string Password) UnpackAuthenticationBuffer(ReadOnlySpan<byte> buffer)
    {
        // The first call has no output buffers, so it only returns the length of each string, including its
        // null terminator.
        uint userNameLength = 0;
        uint domainLength = 0;
        uint passwordLength = 0;
        _ = PInvoke.CredUnPackAuthenticationBuffer(
            UnpackFlags, buffer, default, ref userNameLength, default, ref domainLength, default, ref passwordLength);

        var userName = new char[userNameLength];
        var domain = new char[domainLength];
        var password = new char[passwordLength];
        try
        {
            var isUnpacked = PInvoke.CredUnPackAuthenticationBuffer(
                UnpackFlags, buffer, userName, ref userNameLength, domain, ref domainLength, password, ref passwordLength);
            if (!isUnpacked)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            // Windows can return the domain separately from the user name. Join them into the single string
            // that the rest of the application uses, unless the user name already includes the domain.
            var credential = new NetworkCredential(GetString(userName), string.Empty, GetString(domain));

            return (CredentialUserName.FromCredential(credential), GetString(password));
        }
        finally
        {
            Array.Clear(password);
        }
    }

    // The method takes no cancellation token. The dialog can't be closed from code, and the credentials that
    // the user enters are kept even if the request that opened the dialog is aborted meanwhile.
    private async Task<NetworkCredential?> PromptAsync(string? userName)
    {
        var ownerHandle = await _dispatcher.GetWindowHandleAsync(CancellationToken.None).ConfigureAwait(false);
        if (ownerHandle is null)
        {
            // The application has no main form to own the dialog.
            return null;
        }

        // The dialog blocks the thread that shows it until the user closes it. Show it on a thread of its
        // own, so that the UI thread keeps processing messages and the main form can still close, for example
        // when an installer asks the application to exit. The thread is a background thread, which doesn't
        // keep the process running.
        var entered = await Task.Factory
            .StartNew(
                () => _showDialog(ownerHandle.Value, userName),
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default)
            .ConfigureAwait(false);
        if (entered is not { } values)
        {
            return null;
        }

        // Credentials without a user name can't authenticate to any proxy server, so treat them as no input.
        // The user name is also empty when the user enters only a domain, such as CONTOSO\.
        var credential = CredentialUserName.ToCredential(values.UserName, values.Password);

        return credential.UserName.Length > 0 ? credential : null;
    }

    // Returns null if the user canceled the dialog.
    private static unsafe (string UserName, string Password)? ShowDialog(nint ownerHandle, string? userName)
    {
        var inputBuffer = userName is null ? [] : PackAuthenticationBuffer(userName, password: string.Empty);

        fixed (char* captionPointer = Caption, messagePointer = Message)
        {
            var info = new CREDUI_INFOW
            {
                cbSize = (uint)sizeof(CREDUI_INFOW),
                hwndParent = (HWND)ownerHandle,
                pszCaptionText = captionPointer,
                pszMessageText = messagePointer,
            };
            uint authenticationPackage = 0;

            var result = PInvoke.CredUIPromptForWindowsCredentials(
                info,
                dwAuthError: 0,
                ref authenticationPackage,
                inputBuffer,
                out var outputPointer,
                out var outputSize,
                CREDUIWIN_FLAGS.CREDUIWIN_GENERIC);

            var outputBuffer = new Span<byte>(outputPointer, (int)outputSize);
            try
            {
                return (WIN32_ERROR)result switch
                {
                    WIN32_ERROR.ERROR_SUCCESS => UnpackAuthenticationBuffer(outputBuffer),
                    WIN32_ERROR.ERROR_CANCELLED => null,
                    _ => throw new Win32Exception((int)result),
                };
            }
            finally
            {
                // The buffer holds the password that the user entered. Clear it before freeing it, because
                // freed memory keeps its content until it's reused.
                CryptographicOperations.ZeroMemory(outputBuffer);
                Marshal.FreeCoTaskMem((nint)outputPointer);
            }
        }
    }

    private static string GetString(ReadOnlySpan<char> nullTerminated)
    {
        var end = nullTerminated.IndexOf('\0');

        return new string(end < 0 ? nullTerminated : nullTerminated[..end]);
    }
}
