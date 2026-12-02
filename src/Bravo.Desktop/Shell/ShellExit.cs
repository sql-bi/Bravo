namespace Bravo.Desktop.Shell;

/// <summary>
/// Holds the exit code that <c>DesktopHost.Run</c> returns after the main window has closed.
/// </summary>
/// <remarks>
/// It stays <see cref="ExitCode.Success"/> unless <c>WebViewHost</c> ends the application:
/// <c>MainWindow.OnWebViewEnded</c> then sets the exit code of that failure and closes the window.
/// </remarks>
internal sealed class ShellExit
{
    public int Code { get; set; } = ExitCode.Success;
}
