using System.Threading.Tasks;
using Bravo.Tests.WebView;
using Bravo.WebView;

namespace Bravo.Tests.Shell;

/// <summary>
/// Works with the pages that a feature shows while it runs an operation, and when the operation ends.
/// </summary>
internal static class SceneExtensions
{
    public const string ErrorPage = ".sheet:not([hidden]) .error-scene";
    public const string LoadingPage = ".sheet:not([hidden]) .loader-container";
    public const string SuccessPage = ".sheet:not([hidden]) .success";

    /// <summary>
    /// Closes the page that reports a success.
    /// </summary>
    public static async Task DismissAsync(this WebViewControl webView)
    {
        await webView.ClickAsync($"{SuccessPage} .dismiss");
        await webView.WaitForRemovalAsync(SuccessPage);
    }

    /// <summary>
    /// Clicks the back arrow of a page and waits until the page is gone.
    /// </summary>
    public static async Task GoBackAsync(this WebViewControl webView, string page)
    {
        await webView.ExecuteScriptAsync(
            $"document.querySelector('{page}').closest('.scene').querySelector('.go-back').click()");
        await webView.WaitForRemovalAsync(page);
    }
}
