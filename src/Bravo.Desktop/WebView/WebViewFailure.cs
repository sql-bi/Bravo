namespace Bravo.Desktop.WebView;

/// <summary>
/// The WebView2 failures that <see cref="WebViewFailurePolicy"/> distinguishes.
/// </summary>
internal enum WebViewFailure
{
    /// <summary>
    /// The start page of the web UI, <c>index.html</c>, is not in the content folder.
    /// </summary>
    ContentMissing,

    /// <summary>
    /// The WebView2 Runtime is not installed.
    /// </summary>
    RuntimeMissing,

    /// <summary>
    /// The WebView2 environment or the control could not be created.
    /// </summary>
    /// <remarks>
    /// Possible causes: a damaged runtime, a runtime too old for a WebView2 API that the application calls, a user
    /// data folder that cannot be accessed, or one that a browser process with other browser arguments still uses.
    /// </remarks>
    StartFailed,

    /// <summary>
    /// The renderer process of the web UI exited.
    /// </summary>
    RenderProcessExited,

    /// <summary>
    /// The browser process exited unexpectedly.
    /// </summary>
    /// <remarks>
    /// The control can no longer be used.
    /// </remarks>
    BrowserProcessExited,

    /// <summary>
    /// A failure for which the host does nothing.
    /// </summary>
    /// <remarks>
    /// For example, WebView2 restarts its GPU process by itself, and an unresponsive renderer process is not fatal.
    /// </remarks>
    Transient,
}
