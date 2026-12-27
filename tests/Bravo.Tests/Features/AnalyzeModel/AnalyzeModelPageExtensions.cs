using System.Threading.Tasks;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.Features.AnalyzeModel;

internal static class AnalyzeModelPageExtensions
{
    public const string BadgeOfClosedReport = ".analyze-model .orphan.badge";
    public const string SyncButton = ".analyze-model .ctrl-sync";

    /// <summary>
    /// Closes the only open tab.
    /// </summary>
    public static async Task CloseTabAsync(this WebViewControl webView)
    {
        await webView.ClickAsync(".chrome-tab-close");
        await webView.WaitUntilAsync("document.querySelector('.chrome-tab') === null");
    }

    public static async Task WaitForClosedReportAsync(this WebViewControl webView)
    {
        await webView.WaitUntilAsync($"!document.querySelector('{BadgeOfClosedReport}').hidden");

        Assert.True(await webView.HasStateAsync(SyncButton, "hidden"));
    }

    public static Task WaitForModelAsync(this WebViewControl webView)
    {
        return webView.WaitUntilAsync("document.querySelector('.analyze-model .tabulator-row') !== null");
    }
}
