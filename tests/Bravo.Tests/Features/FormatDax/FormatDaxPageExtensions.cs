using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Tests.PowerBI.Desktop;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;

namespace Bravo.Tests.Features.FormatDax;

internal static class FormatDaxPageExtensions
{
    public const string AnalyzeNow = ".dax-formatter .manual-analyze";
    public const string AutomaticPreviewSwitch = $"{Page} .automatic-preview";
    public const string ConfirmDialog = "#dialog-confirm-analyze-measures";
    public const string FormatSelected = $"{Page} .do-format";
    public const string HeaderCheckbox = $"{Page} .tabulator-header input[type=checkbox]";
    public const string Page = ".sheet:not([hidden]) .dax-formatter";
    public const string Preview = ".dax-formatter .gen-preview";
    public const string PreviewAll = ".dax-formatter .gen-preview-all";
    public const string PreviewArea = ".dax-formatter .preview-overlay";
    public const string ReportMeasures = "Average Amount|Total Amount";
    public const string SyncButton = ".dax-formatter .ctrl-sync";

    // The last row of the table counts the selected measures.
    private const string Rows = $"[...document.querySelectorAll('{Page} .tabulator-row:not(.tabulator-calcs)')]";

    /// <summary>
    /// Changes an option in the Options dialog. The value is a JavaScript expression.
    /// </summary>
    public static async Task ChangeOptionAsync(this WebViewControl webView, string option, string value)
    {
        const string Dialog = "#dialog-options";
        var control = $"document.querySelector('#customoptions-formatting-{option} .listener')";
        await webView.ClickAsync("#ctrl-options");
        await webView.WaitForElementAsync($"{Dialog} #item-formatting");
        await webView.ClickAsync($"{Dialog} #item-formatting");
        await webView.WaitUntilAsync($"{control} !== null");
        var property = value is "true" or "false" ? "checked" : "value";
        await webView.ExecuteScriptAsync($"{control}.{property} = {value}");
        await webView.ExecuteScriptAsync($"{control}.dispatchEvent(new Event('change'))");
        await webView.ClickAsync($"{Dialog} .ctrl-close");
        await webView.WaitForRemovalAsync(Dialog);
    }

    /// <summary>
    /// Selects a measure, or removes it from the selection.
    /// </summary>
    public static Task ClickCheckboxAsync(this WebViewControl webView, string measure)
    {
        return webView.ExecuteScriptAsync($"{FindRow(measure)}.querySelector('.column-select input').click()");
    }

    public static async Task ClickMeasureAsync(this WebViewControl webView, string name)
    {
        var row = FindRow(name);
        await webView.WaitUntilAsync($"{row} !== undefined");
        await webView.ExecuteScriptAsync($"{row}.click()");
    }

    /// <summary>
    /// Opens a measure and brings its preview to the front.
    /// </summary>
    public static async Task OpenPreviewAsync(this WebViewControl webView, string measure)
    {
        await webView.ClickMeasureAsync(measure);
        await webView.ClickAsync("#item-formatted");
    }

    /// <summary>
    /// Goes to Format DAX and waits until it lists the measures, whose names are separated by a vertical bar.
    /// </summary>
    public static async Task OpenFormatDaxAsync(this WebViewControl webView, string measures)
    {
        await webView.ClickAsync("#item-DaxFormatter");
        await webView.WaitForMeasuresAsync(measures);
    }

    /// <summary>
    /// Opens the report "Sales" and goes to Format DAX.
    /// </summary>
    public static async Task OpenFormatDaxOfReportAsync(this WebViewControl webView, string measures = ReportMeasures)
    {
        await webView.OpenReportAsync("Sales");
        await webView.WaitForModelAsync();
        await webView.OpenFormatDaxAsync(measures);
    }

    public static Task SearchAsync(this WebViewControl webView, string text)
    {
        var searchBox = $"document.querySelector('{Page} .search input')";

        return webView.ExecuteScriptAsync(
            $"{searchBox}.value = '{text}'; {searchBox}.dispatchEvent(new KeyboardEvent('keyup'))");
    }

    public static async Task SyncFormatDaxAsync(this WebViewControl webView)
    {
        await webView.ClickAsync(SyncButton);
        await webView.WaitForRemovalAsync(".syncing");
    }

    /// <summary>
    /// Waits until one of the two editors, "current" or "formatted", has this code.
    /// </summary>
    public static Task WaitForCodeAsync(this WebViewControl webView, string editor, string code)
    {
        return webView.WaitUntilAsync(
            $"document.querySelector('#body-{editor} .CodeMirror').CodeMirror.getValue()"
                + $" === {JsonSerializer.Serialize(code)}");
    }

    public static Task WaitForMeasuresAsync(this WebViewControl webView, string names)
    {
        return webView.WaitUntilAsync(
            $"{Rows}.map(row => row.innerText.trim()).join('|') === {JsonSerializer.Serialize(names)}");
    }

    /// <summary>
    /// Waits until this many measures are selected, including the ones that a search hides.
    /// </summary>
    public static Task WaitForSelectionAsync(this WebViewControl webView, int count)
    {
        var isDisabled = count == 0 ? "true" : "false";

        return webView.WaitUntilAsync(
            $"document.querySelector('{Page} .tabulator-calcs-bottom').innerText.trim() === '{count} Selected'"
                + $" && document.querySelector('{FormatSelected}').hasAttribute('disabled') === {isDisabled}");
    }

    /// <summary>
    /// Waits until a measure has an icon, such as "icon-completed". An empty name waits until it has none.
    /// </summary>
    public static Task WaitForStatusAsync(this WebViewControl webView, string measure, string icon)
    {
        var row = FindRow(measure);
        var condition = icon.Length == 0
            ? $"{row}.querySelector('.column-icon > *') === null"
            : $"{row}.querySelector('.column-icon .{icon}') !== null";

        return webView.WaitUntilAsync(condition);
    }

    public static Task WaitForSummaryAsync(this WebViewControl webView, string text)
    {
        return webView.WaitUntilAsync(
            $"document.querySelector('{Page} .summary p').innerText === {JsonSerializer.Serialize(text)}");
    }

    private static string FindRow(string measure)
    {
        return $"{Rows}.find(row => row.innerText.trim() === {JsonSerializer.Serialize(measure)})";
    }
}
