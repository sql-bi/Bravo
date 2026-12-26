using System;
using Bravo.Core.Settings;
using Microsoft.Web.WebView2.WinForms;

namespace Bravo.Shell;

internal sealed class MainFormOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether the browser's developer tools are available, along with its default
    /// context menu, keyboard shortcuts and script dialogs.
    /// </summary>
    public bool AreDeveloperToolsEnabled { get; set; }

    /// <summary>
    /// Gets the settings that WebView2 reads before the browser starts, such as its data folder.
    /// </summary>
    public CoreWebView2CreationProperties CreationProperties { get; } = new();

    /// <summary>
    /// Gets or sets the address of the page. Its fragment contains the API key and the theme.
    /// </summary>
    public Uri PageAddress { get; set; } = null!;

    /// <summary>
    /// Gets or sets the theme of the splash screen.
    /// </summary>
    public Theme Theme { get; set; }
}
