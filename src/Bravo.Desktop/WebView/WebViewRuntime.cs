using Microsoft.Web.WebView2.Core;

namespace Bravo.Desktop.WebView;

internal static class WebViewRuntime
{
    /// <summary>
    /// Returns the version of the WebView2 Runtime that this process would load, or <see langword="null"/> if
    /// no runtime is installed.
    /// </summary>
    public static string? GetVersion()
    {
        try
        {
            return CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            return null;
        }
    }
}
