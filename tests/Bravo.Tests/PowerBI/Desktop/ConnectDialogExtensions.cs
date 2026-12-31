using System.Threading.Tasks;
using Bravo.Tests.WebView;
using Bravo.WebView;

namespace Bravo.Tests.PowerBI.Desktop;

internal static class ConnectDialogExtensions
{
    public const string OpenButton = "#dialog-connect .button[data-action=ok]";

    /// <summary>
    /// Opens a report through the connect dialog. The report must be the only one in the dialog.
    /// </summary>
    public static async Task OpenReportAsync(this WebViewControl webView, string name)
    {
        // A dialog that has just closed stays in the page while it fades out, and the clicks below would go to it.
        await webView.WaitUntilAsync("document.querySelector('#dialog-connect') === null");
        await webView.ClickAsync(".quick-attach-pbi");
        await webView.WaitForReportsAsync(name);
        await webView.ClickAsync("#dialog-connect .tabulator-row");
        await webView.ClickAsync(OpenButton);
    }

    /// <summary>
    /// Waits until the connect dialog lists these reports, whose names are separated by a vertical bar.
    /// </summary>
    public static Task WaitForReportsAsync(this WebViewControl webView, string names)
    {
        const string Rows = "[...document.querySelectorAll('#dialog-connect .tabulator-row')]";

        return webView.WaitUntilAsync($"{Rows}.map(row => row.innerText).join('|') === '{names}'");
    }
}
