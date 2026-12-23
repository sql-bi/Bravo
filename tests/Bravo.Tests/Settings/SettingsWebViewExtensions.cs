using System.Threading.Tasks;
using Bravo.Tests.WebView;
using Bravo.WebView;

namespace Bravo.Tests.Settings;

internal static class SettingsWebViewExtensions
{
    /// <summary>
    /// Waits until the page has saved the settings for the first time.
    /// </summary>
    public static Task WaitForSaveAsync(this WebViewControl webView)
    {
        // The page reads the settings once, so the second completed request is the save.
        return webView.WaitUntilAsync(
            "performance.getEntriesByType('resource').filter(e => e.name.endsWith('/api/settings')).length > 1");
    }
}
