using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Network;
using Bravo.Desktop.Interop;
using Bravo.Desktop.Shell;

namespace Bravo.Desktop.Network;

/// <summary>
/// Asks for the credentials of the proxy server with the dialog box of Windows for credentials, over the main
/// window.
/// </summary>
internal sealed class ProxyCredentialDialog(MainWindowDispatcher dispatcher) : IProxyCredentialDialog
{
    // The caption and the message of 1.0.x. The dialog box shows them in English whatever language the page has.
    private const string Caption = "Enter proxy credentials";
    private const string Message = "Enter credentials to authenticate to the HTTP Proxy";

    private readonly MainWindowDispatcher _dispatcher = dispatcher;

    public Task<NetworkCredential?> ShowAsync(string? userName, CancellationToken cancellationToken)
    {
        // On the thread of the main window, which owns the dialog box. While the application has no window the
        // dialog box is not shown, and the result is null.
        return _dispatcher.RunAsync(windowHandle => Prompt(windowHandle, userName), cancellationToken);
    }

    private static NetworkCredential? Prompt(nint windowHandle, string? userName)
    {
        var entered = CredentialDialogInterop.Prompt(windowHandle, Caption, Message, userName);

        // An entry with an empty user name counts as no entry: it could answer no proxy server.
        if (entered is not { UserName.Length: > 0 } credentials)
        {
            return null;
        }

        return CredentialUserName.ToCredential(credentials.UserName, credentials.Password);
    }
}
