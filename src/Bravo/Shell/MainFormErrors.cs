using System;
using Bravo.Dialogs;

namespace Bravo.Shell;

/// <summary>
/// The errors that leave Bravo's window without its page.
/// </summary>
internal static class MainFormErrors
{
    public static FatalError BrowserStartFailed { get; } = new(
        "Bravo can't start",
        "Microsoft Edge WebView2, which Bravo uses to display its window, didn't start. To try again, restart Bravo.");

    public static FatalError BrowserTerminated { get; } = new(
        "Bravo needs to close",
        "Microsoft Edge WebView2, which Bravo uses to display its window, stopped unexpectedly. To keep working, "
            + "restart Bravo.");

    public static FatalError PageNotLoaded { get; } = new(
        "Bravo can't start",
        "The contents of Bravo's window didn't load. To try again, restart Bravo.");

    public static FatalError RuntimeNotFound { get; } = new(
        "Bravo needs the WebView2 Runtime",
        "The Microsoft Edge WebView2 Runtime isn't installed on this computer. To use Bravo, install the runtime, "
            + "then start Bravo again.")
    {
        // The Evergreen Bootstrapper, which downloads and installs the right runtime for the computer.
        Link = new("Download the WebView2 Runtime", new Uri("https://go.microsoft.com/fwlink/p/?LinkId=2124703")),
    };
}
