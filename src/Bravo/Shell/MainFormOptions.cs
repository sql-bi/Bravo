using System;
using Bravo.Core.Settings;
using Microsoft.Web.WebView2.WinForms;

namespace Bravo.Shell;

internal sealed class MainFormOptions
{
    /// <summary>
    /// Whether to turn on the browser's developer tools, along with its default context menu, keyboard shortcuts and
    /// script dialogs.
    /// </summary>
    public bool AreDeveloperToolsEnabled { get; set; }

    /// <summary>
    /// The settings WebView2 reads before the browser starts, such as the folder where it keeps its data.
    /// </summary>
    public CoreWebView2CreationProperties CreationProperties { get; } = new();

    /// <summary>
    /// The address of the page that the window shows, with the API key and the theme in its fragment.
    /// </summary>
    public Uri PageAddress { get; set; } = null!;

    /// <summary>
    /// The theme of the splash screen.
    /// </summary>
    public Theme Theme { get; set; }
}
