using System.Linq;
using System.Threading.Tasks;
using Bravo.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.Shell;

internal static class MainFormExtensions
{
    public static WebViewControl GetWebView(this MainForm window)
    {
        return window.Controls.OfType<WebViewControl>().Single();
    }

    /// <summary>
    /// Shows the window and waits until the page has started and drawn its home page.
    /// </summary>
    public static async Task<WebViewControl> ShowHomePageAsync(this MainForm window)
    {
        var webView = await window.ShowPageAsync();
        await webView.WaitUntilAsync("document.querySelector('.welcome') !== null");

        return webView;
    }

    public static async Task<WebViewControl> ShowPageAsync(this MainForm window)
    {
        var webView = window.GetWebView();
        var completed = await webView.NavigateAsync(window.Show);

        Assert.True(completed.IsSuccess);

        return webView;
    }
}
