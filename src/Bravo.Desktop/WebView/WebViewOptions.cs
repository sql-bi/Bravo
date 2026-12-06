namespace Bravo.Desktop.WebView;

/// <summary>
/// Options for the <see cref="WebViewManager"/>.
/// </summary>
internal sealed class WebViewOptions
{
    /// <summary>
    /// Gets or sets the WebView2 user data folder, which holds the browser profile, including what the web UI
    /// keeps in <c>localStorage</c>. WebView2 creates the folder.
    /// </summary>
    public string UserDataFolder { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the full path of the web UI start page, such as <c>wwwroot\index.html</c> in the
    /// application directory. WebView2 serves the directory of the page under
    /// <see cref="WebViewManager.AppOrigin"/>.
    /// </summary>
    public string HostPage { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value that indicates whether DevTools and the browser accelerator keys, such as F12 and
    /// F5, are enabled. The default is <see langword="false"/>.
    /// </summary>
    public bool AreDevToolsEnabled { get; set; }
}
