namespace Bravo.Desktop.WebView;

/// <summary>
/// Specifies why WebView2 can't show the web UI.
/// </summary>
internal enum WebViewFailure
{
    /// <summary>
    /// The web UI start page wasn't found.
    /// </summary>
    HostPageNotFound,

    /// <summary>
    /// The WebView2 Runtime isn't installed.
    /// </summary>
    RuntimeNotFound,

    /// <summary>
    /// The WebView2 environment or the control couldn't be created. The runtime might be damaged, its user data
    /// folder might be inaccessible, or a browser process that was started with other arguments might still be
    /// using that folder.
    /// </summary>
    InitializationFailed,

    /// <summary>
    /// The render process that shows the web UI exited unexpectedly.
    /// </summary>
    RenderProcessExited,

    /// <summary>
    /// The browser process exited unexpectedly, which leaves the control unusable.
    /// </summary>
    BrowserProcessExited,
}
