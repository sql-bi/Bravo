namespace Bravo.Desktop;

/// <summary>
/// Defines the process exit codes.
/// </summary>
/// <remarks>
/// An unhandled exception ends the process with the .NET runtime exit code instead.
/// </remarks>
internal static class ExitCode
{
    /// <summary>
    /// The main window was closed, or this process redirected its activation to the running instance.
    /// </summary>
    public const int Success = 0;

    /// <summary>
    /// Another instance is running, and this process couldn't redirect its activation to it.
    /// </summary>
    public const int ActivationNotDelivered = 1;

    /// <summary>
    /// The web UI start page, <c>wwwroot\index.html</c>, is missing from the application directory.
    /// </summary>
    public const int UserInterfaceMissing = 2;

    /// <summary>
    /// The WebView2 Runtime is installed, but the WebView2 environment or the control couldn't be created.
    /// </summary>
    public const int WebViewUnavailable = 3;

    /// <summary>
    /// The WebView2 processes failed more times than the application can recover from.
    /// </summary>
    public const int WebViewFailed = 4;

    /// <summary>
    /// A policy registry key exists but can't be read. The application doesn't run without its policies.
    /// </summary>
    public const int PoliciesUnreadable = 5;

    /// <summary>
    /// The WebView2 Runtime is not installed.
    /// </summary>
    public const int WebViewRuntimeMissing = 1223;
}
