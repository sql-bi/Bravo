using System.Threading.Tasks;
using Bravo.Tests.WebView;
using Bravo.WebView;

namespace Bravo.Tests.Shell;

internal static class TabExtensions
{
    /// <summary>
    /// Brings a tab to the front.
    /// </summary>
    public static Task ClickTabAsync(this WebViewControl webView, string name)
    {
        // The tabs react to the pointer, not to a click.
        return webView.ExecuteScriptAsync(
            $"{FindTab(name)}.querySelector('.chrome-tab-drag-handle')"
                + ".dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, button: 0 }))");
    }

    /// <summary>
    /// Closes every tab except this one, with the command in its context menu.
    /// </summary>
    public static async Task CloseOtherTabsAsync(this WebViewControl webView, string name)
    {
        await webView.ExecuteScriptAsync(
            $"{FindTab(name)}.dispatchEvent(new MouseEvent('auxclick', {{ bubbles: true, button: 2 }}))");
        await webView.ExecuteScriptAsync(
            "[...document.querySelectorAll('.contextualMenuItem')]"
                + ".find(item => item.innerText.trim() === 'Close others').click()");
        await webView.WaitUntilAsync("document.querySelectorAll('.chrome-tab').length === 1");
    }

    /// <summary>
    /// Closes the only open tab.
    /// </summary>
    public static async Task CloseTabAsync(this WebViewControl webView)
    {
        await webView.ClickAsync(".chrome-tab-close");
        await webView.WaitForRemovalAsync(".chrome-tab");
    }

    /// <summary>
    /// Waits until a new tab has loaded its model, which it shows on Analyze Model.
    /// </summary>
    public static Task WaitForModelAsync(this WebViewControl webView)
    {
        return webView.WaitForElementAsync(".analyze-model .tabulator-row");
    }

    /// <summary>
    /// Waits until these tabs are open, in this order and separated by a vertical bar.
    /// </summary>
    /// <param name="current">The tab in front. By default, the only one.</param>
    public static Task WaitForTabsAsync(this WebViewControl webView, string names, string? current = null)
    {
        return webView.WaitUntilAsync(
            $"[...document.querySelectorAll('.chrome-tab')].map(tab => tab.innerText.trim()).join('|') === '{names}'"
                + $" && document.querySelector('.chrome-tab[active]')?.innerText.trim() === '{current ?? names}'");
    }

    private static string FindTab(string name)
    {
        return $"[...document.querySelectorAll('.chrome-tab')].find(tab => tab.innerText.trim() === '{name}')";
    }
}
