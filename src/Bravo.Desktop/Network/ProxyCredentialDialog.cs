using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Network;
using Bravo.Desktop.Interop;
using Bravo.Desktop.Shell;

namespace Bravo.Desktop.Network;

/// <summary>
/// Prompts for the proxy credentials with the Windows credential dialog, shown as a modal dialog of the main
/// window.
/// </summary>
internal sealed class ProxyCredentialDialog(MainWindowDispatcher dispatcher) : IProxyCredentialDialog
{
    // The caption and the message of 1.0.x. They are not localized: the dialog shows them in English whatever the
    // language of the user interface.
    private const string Caption = "Enter proxy credentials";
    private const string Message = "Enter credentials to authenticate to the HTTP Proxy";

    private readonly MainWindowDispatcher _dispatcher = dispatcher;

    public Task<NetworkCredential?> ShowAsync(string? userName, CancellationToken cancellationToken)
    {
        // Run on the UI thread of the main window, which owns the dialog. If the application has no window, the
        // dialog is not shown and the result is null.
        return _dispatcher.RunAsync(windowHandle => Prompt(windowHandle, userName), cancellationToken);
    }

    private static NetworkCredential? Prompt(nint windowHandle, string? userName)
    {
        var entered = CredentialDialogInterop.Prompt(windowHandle, Caption, Message, userName);

        // Treat an empty user name as no input: such credentials cannot authenticate to any proxy.
        if (entered is not { UserName.Length: > 0 } credentials)
        {
            return null;
        }

        return CredentialUserName.ToCredential(credentials.UserName, credentials.Password);
    }
}
