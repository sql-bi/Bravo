using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Tests.PowerBI.Desktop;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;

namespace Bravo.Tests.Features.ManageDates;

internal static class ManageDatesPageExtensions
{
    public const string ApplyButton = $"{PreviewPage} .do-proceed";
    public const string Page = ".sheet:not([hidden]) .manage-dates";
    public const string PreviewButton = $"{Page} .do-proceed";
    public const string PreviewPage = ".sheet:not([hidden]) .manage-dates-preview";
    public const string SyncButton = $"{Page} .ctrl-sync";

    /// <summary>
    /// Changes an option, as a user does. The option is the ID of its row in the page.
    /// </summary>
    public static Task ChangeDateOptionAsync(this WebViewControl webView, string option, string value)
    {
        var box = $"document.querySelector('{Page} #{option} .listener')";

        return webView.ExecuteScriptAsync(
            $"{box}.value = {JsonSerializer.Serialize(value)}; {box}.dispatchEvent(new Event('change'))");
    }

    /// <summary>
    /// Shows the content of an item in a list or in the preview.
    /// </summary>
    public static Task ExpandAsync(this WebViewControl webView, string row)
    {
        return webView.ExecuteScriptAsync($"{row}.querySelector('.tree-toggle').click()");
    }

    public static string FindItem(string option, string name)
    {
        return FindRow($"{Page} #{option}", name);
    }

    public static string FindRow(string list, string name)
    {
        return $"[...document.querySelectorAll('{list} .tabulator-row')]"
            + $".find(row => row.querySelector('.column-name').innerText.trim() === {JsonSerializer.Serialize(name)})";
    }

    /// <summary>
    /// Opens a report and goes to Manage Dates. It doesn't wait for the options.
    /// </summary>
    public static async Task OpenManageDatesAsync(this WebViewControl webView, string report)
    {
        await webView.OpenReportAsync(report);
        await webView.WaitForModelAsync();
        await webView.ClickAsync("#item-ManageDates");
    }

    /// <summary>
    /// Opens the preview and waits until it shows the changes.
    /// </summary>
    public static async Task OpenDatesPreviewAsync(this WebViewControl webView)
    {
        await webView.ClickAsync(PreviewButton);
        await webView.WaitForElementAsync(ApplyButton);
    }

    /// <summary>
    /// Opens one of the panes with the options, by its position.
    /// </summary>
    public static Task OpenPaneAsync(this WebViewControl webView, DatePane pane)
    {
        return webView.ExecuteScriptAsync(
            $"document.querySelectorAll('{Page} .date-config .menu .name')[{(int)pane}].click()");
    }

    public static Task<string?> ReadDateOptionAsync(this WebViewControl webView, string option)
    {
        var box = $"document.querySelector('{Page} #{option} .listener')";

        return webView.EvaluateAsync(
            $"({box}.tagName === 'SELECT' ? {box}.selectedOptions[0].text"
                + $" : {box}.type === 'checkbox' ? String({box}.checked) : {box}.value)");
    }

    /// <summary>
    /// Returns the IDs of the options that a pane shows, separated by a vertical bar.
    /// </summary>
    public static Task<string?> ReadVisibleDateOptionsAsync(this WebViewControl webView)
    {
        return webView.EvaluateAsync(
            $"[...document.querySelectorAll('{Page} .options .option:not([hidden])')]"
                + ".filter(option => option.offsetParent).map(option => option.id).join('|')");
    }

    /// <summary>
    /// Scrolls to an option. The lists don't show their items until they're in view.
    /// </summary>
    public static Task ScrollToOptionAsync(this WebViewControl webView, string option)
    {
        return webView.ExecuteScriptAsync($"document.querySelector('{Page} #{option}').scrollIntoView()");
    }

    /// <summary>
    /// Waits until the model check is over and returns its text on a single line.
    /// </summary>
    public static async Task<string?> WaitForModelCheckAsync(this WebViewControl webView, string text)
    {
        var status = $"document.querySelector('{Page} .model-check .status')?.innerText.replace(/\\s+/g, ' ')";
        await webView.WaitUntilAsync($"({status})?.includes({JsonSerializer.Serialize(text)}) === true");

        return await webView.EvaluateAsync(status);
    }
}
