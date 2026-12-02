namespace Bravo.Desktop;

/// <summary>
/// The exit codes that <c>Program.Main</c> returns.
/// </summary>
/// <remarks>
/// An unhandled exception ends the process with the exit code of the .NET runtime instead, and the crash reporter
/// always returns <see cref="Success"/>.
/// </remarks>
internal static class ExitCode
{
    /// <summary>
    /// The main window was closed, or this process delivered its activation request to the running instance.
    /// </summary>
    public const int Success = 0;

    /// <summary>
    /// Another process owns the single instance, and this process could not deliver its activation request to it.
    /// </summary>
    public const int ActivationNotDelivered = 1;

    /// <summary>
    /// The start page of the web UI, <c>wwwroot\index.html</c>, is not next to the executable.
    /// </summary>
    public const int UserInterfaceMissing = 2;

    /// <summary>
    /// The WebView2 Runtime is installed, but the WebView2 environment or the control could not be created.
    /// </summary>
    public const int WebViewUnavailable = 3;

    /// <summary>
    /// WebView2 processes failed more often than <c>WebViewFailurePolicy</c> recovers from.
    /// </summary>
    public const int WebViewFailed = 4;

    /// <summary>
    /// A key of the policies of the application exists and cannot be read: the application does not run without
    /// them.
    /// </summary>
    public const int PoliciesUnreadable = 5;

    /// <summary>
    /// The WebView2 Runtime is not installed.
    /// </summary>
    public const int WebViewRuntimeMissing = 1223;
}
