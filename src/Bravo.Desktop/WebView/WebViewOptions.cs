namespace Bravo.Desktop.WebView;

/// <summary>
/// The settings of <see cref="WebViewHost"/> that depend on the installation and on the build.
/// </summary>
/// <remarks>
/// <c>AddWebView</c> computes them for the application; a test passes folders of its own.
/// </remarks>
internal sealed record WebViewOptions
{
    /// <summary>
    /// The WebView2 user data folder: the browser profile, which holds what the web UI stores, such as
    /// <c>localStorage</c>, and the files of WebView2 itself.
    /// </summary>
    /// <remarks>
    /// WebView2 creates the folder.
    /// </remarks>
    public required string UserDataFolder { get; init; }

    /// <summary>
    /// The folder with <c>index.html</c> and the other files of the web UI, which WebView2 serves under
    /// <see cref="PageAddress.Origin"/>.
    /// </summary>
    public required string ContentFolder { get; init; }

    /// <summary>
    /// Whether DevTools and the browser accelerator keys are enabled.
    /// </summary>
    public required bool AreDeveloperToolsEnabled { get; init; }
}
