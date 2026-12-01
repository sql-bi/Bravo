namespace Bravo.Desktop.WebView;

/// <summary>
/// The action that <see cref="WebViewHost"/> takes after a WebView2 failure.
/// </summary>
internal enum WebViewRecovery
{
    /// <summary>
    /// No action.
    /// </summary>
    None,

    /// <summary>
    /// Reload the web UI in the same control.
    /// </summary>
    Reload,

    /// <summary>
    /// Dispose the control, then create a new WebView2 environment and a new control.
    /// </summary>
    Recreate,

    /// <summary>
    /// Show an error message and end the application.
    /// </summary>
    End,
}
