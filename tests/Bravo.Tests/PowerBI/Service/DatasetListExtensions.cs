using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Tests.WebView;
using Bravo.WebView;

namespace Bravo.Tests.PowerBI.Service;

internal static class DatasetListExtensions
{
    public const string List = "#body-connect-pbi";
    public const string OpenButton = "#dialog-connect .button[data-action=ok]";

    /// <summary>
    /// Shows "Datasets on powerbi.com" in the "Open" dialog.
    /// </summary>
    public static async Task ShowDatasetsAsync(this WebViewControl webView)
    {
        // A dialog that has just closed stays in the page while it fades out.
        await webView.WaitForRemovalAsync("#dialog-connect");
        await webView.ClickAsync(".chrome-tabs-add");
        await webView.WaitForElementAsync("#item-connect-pbi");
        await webView.ClickAsync("#item-connect-pbi");
        await webView.WaitForElementAsync($"{List} .list");
    }

    /// <summary>
    /// Waits until the list shows only the given names, sorted and separated by a vertical bar.
    /// </summary>
    public static Task WaitForDatasetsAsync(this WebViewControl webView, string names)
    {
        return webView.WaitUntilAsync(
            $$"""
            [...document.querySelectorAll('{{List}} .tabulator-row [tabulator-field=name]')]
                .map(cell => cell.innerText.trim()).join('|') === {{JsonSerializer.Serialize(names)}}
            """);
    }

    public static async Task SelectDatasetAsync(this WebViewControl webView, string name)
    {
        var row = $$"""
            [...document.querySelectorAll('{{List}} .tabulator-row')]
                .find(row => row.innerText.includes({{JsonSerializer.Serialize(name)}}))
            """;
        await webView.WaitUntilAsync($"!!({row})");
        await webView.ExecuteScriptAsync($"({row}).click()");
    }

    public static async Task OpenDatasetAsync(this WebViewControl webView, string name)
    {
        await webView.ShowDatasetsAsync();
        await webView.SelectDatasetAsync(name);
        await webView.ClickAsync(OpenButton);
    }
}
