using System;
using Bravo.Dialogs;
using Microsoft.Web.WebView2.Core;

namespace Bravo.Shell;

internal static class MainFormErrors
{
    public static FatalError RuntimeNotFound { get; } = new(
        "Bravo needs the WebView2 Runtime",
        "The Microsoft Edge WebView2 Runtime is not installed on this computer. To use Bravo, install the runtime, "
            + "then start Bravo again.",
        "WebView2 Runtime not found")
    {
        // This is the Evergreen Bootstrapper, which downloads and installs the right runtime for the computer.
        Link = new("&Download the WebView2 Runtime", new Uri("https://go.microsoft.com/fwlink/p/?LinkId=2124703")),
    };

    public static FatalError BrowserStartFailed(Exception exception)
    {
        return new(
            "Bravo cannot start",
            "Microsoft Edge WebView2, which Bravo uses to display its window, did not start. To try again, restart "
                + "Bravo.",
            $"browser start failed, 0x{exception.HResult:X8}, {exception.Message}");
    }

    public static FatalError BrowserTerminated(CoreWebView2ProcessFailedEventArgs failure)
    {
        return new(
            "Bravo needs to close",
            "Microsoft Edge WebView2, which Bravo uses to display its window, stopped unexpectedly. To keep working, "
                + "restart Bravo.",
            $"{failure.ProcessFailedKind}, {failure.Reason}, exit code 0x{failure.ExitCode:X8}");
    }

    public static FatalError PageNotLoaded(CoreWebView2NavigationCompletedEventArgs navigation)
    {
        return new(
            "Bravo cannot start",
            "The contents of Bravo's window did not load. To try again, restart Bravo.",
            $"page not loaded, {navigation.WebErrorStatus}, HTTP status {navigation.HttpStatusCode}");
    }
}
