using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Tests.PowerBI.Desktop;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;

namespace Bravo.Tests.Features.ExportData;

internal static class ExportDataPageExtensions
{
    public const string DelimiterBox = $"{Page} #customdelimiter input";
    public const string ExportSelected = $"{Page} .do-export";
    public const string HeaderCheckbox = $"{Page} .tabulator-header input[type=checkbox]";
    public const string Page = ".sheet:not([hidden]) .export-data";
    public const string SyncButton = $"{Page} .ctrl-sync";

    // The last row of the table counts the selected tables.
    private const string Rows = $"[...document.querySelectorAll('{Page} .tabulator-row:not(.tabulator-calcs)')]";

    /// <summary>
    /// Chooses an option of the export. The option is the ID of its row in the page.
    /// </summary>
    public static Task ChangeExportOptionAsync(this WebViewControl webView, string option, string value)
    {
        var box = $"document.querySelector('{Page} #{option} select')";

        return webView.ExecuteScriptAsync($"{box}.value = '{value}'; {box}.dispatchEvent(new Event('change'))");
    }

    public static Task ClickTableAsync(this WebViewControl webView, string name)
    {
        return webView.ExecuteScriptAsync($"{FindRow(name)}.click()");
    }

    /// <summary>
    /// Returns the classes of a table's row and icon, and the tooltip of the icon.
    /// </summary>
    public static async Task<string?> DescribeTableAsync(this WebViewControl webView, string name)
    {
        var icon = $"{FindRow(name)}.querySelector('.column-icon > *')";

        return await webView.EvaluateAsync($"{FindRow(name)}.className + ' ' + {icon}.className + ': ' + {icon}.title");
    }

    /// <summary>
    /// Opens a report and goes to Export Data.
    /// </summary>
    public static async Task OpenExportDataAsync(this WebViewControl webView, string report, string tables)
    {
        await webView.OpenReportAsync(report);
        await webView.WaitForModelAsync();
        await webView.ClickAsync("#item-ExportData");
        await webView.WaitForTablesAsync(tables);
    }

    /// <summary>
    /// Puts text into a box in place of its content, as a paste does.
    /// </summary>
    public static Task PasteAsync(this WebViewControl webView, string selector, string text)
    {
        var box = $"document.querySelector('{selector}')";

        return webView.ExecuteScriptAsync(
            $"{box}.focus(); {box}.select();"
                + $" document.execCommand('insertText', false, {JsonSerializer.Serialize(text)})");
    }

    public static Task<string?> ReadExportOptionAsync(this WebViewControl webView, string option)
    {
        return webView.EvaluateAsync($"document.querySelector('{Page} #{option} select').value");
    }

    /// <summary>
    /// Returns the name, the rows and the size of a table, separated by a vertical bar.
    /// </summary>
    public static Task<string?> ReadTableRowAsync(this WebViewControl webView, string name)
    {
        return webView.EvaluateAsync(
            $"[...{FindRow(name)}.querySelectorAll('.tabulator-cell')].slice(2)"
                + ".map(cell => cell.innerText.trim()).join('|')");
    }

    /// <summary>
    /// Returns the IDs of the options that the page shows, separated by a vertical bar.
    /// </summary>
    public static Task<string?> ReadVisibleExportOptionsAsync(this WebViewControl webView)
    {
        return webView.EvaluateAsync(
            $"[...document.querySelectorAll('{Page} .options .option:not([hidden])')]"
                + ".map(option => option.id).join('|')");
    }

    public static Task SearchTableAsync(this WebViewControl webView, string text)
    {
        return webView.PasteAsync($"{Page} .search input", text);
    }

    public static async Task SyncExportDataAsync(this WebViewControl webView)
    {
        await webView.ClickAsync(SyncButton);
        await webView.WaitForRemovalAsync(".syncing");
    }

    /// <summary>
    /// Waits until this many tables are selected, including the ones that a search hides.
    /// </summary>
    public static Task WaitForSelectedTablesAsync(this WebViewControl webView, int count)
    {
        var isDisabled = count == 0 ? "true" : "false";

        return webView.WaitUntilAsync(
            $"document.querySelector('{Page} .tabulator-calcs-bottom .column-name').innerText.trim()"
                + $" === '{count} Selected'"
                + $" && document.querySelector('{ExportSelected}').hasAttribute('disabled') === {isDisabled}");
    }

    /// <summary>
    /// Waits until the page lists these tables, whose names are separated by a vertical bar.
    /// </summary>
    public static Task WaitForTablesAsync(this WebViewControl webView, string names)
    {
        return webView.WaitUntilAsync(
            $"{Rows}.map(row => row.querySelector('.column-name').innerText.trim()).join('|')"
                + $" === {JsonSerializer.Serialize(names)}");
    }

    private static string FindRow(string name)
    {
        return $"{Rows}.find(row => row.querySelector('.column-name').innerText.trim()"
            + $" === {JsonSerializer.Serialize(name)})";
    }
}
