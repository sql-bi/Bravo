using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.PowerBI.Desktop;

public sealed class ConnectDialogTests
{
    // Nothing can listen on this port, so the reports of these instances have a problem.
    private const int ClosedPort = 0;

    [Fact]
    public Task Show_FollowsOpenReports() => UIThread.RunAsync(async () =>
    {
        var sales = new DesktopInstance(ClosedPort, "Sales");
        var budget = new DesktopInstance(ClosedPort, "Budget & <b>Forecast</b>");
        var instanceDiscovery = new FakeDesktopInstanceDiscovery(sales, budget);
        await using var fixture = await MainFormFixture.StartAsync(instanceDiscovery: instanceDiscovery);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();

        await webView.ClickAsync(".quick-attach-pbi");
        await WaitForReportsAsync(webView, "Budget & <b>Forecast</b>|Sales");
        instanceDiscovery.Instances = [sales];

        await WaitForReportsAsync(webView, "Sales");
    });

    [Fact]
    public Task Open_ShowsProblemOfReport() => UIThread.RunAsync(async () =>
    {
        var instanceDiscovery = new FakeDesktopInstanceDiscovery(new DesktopInstance(ClosedPort, "Sales"));
        await using var fixture = await MainFormFixture.StartAsync(instanceDiscovery: instanceDiscovery);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await webView.ClickAsync(".quick-attach-pbi");
        await WaitForReportsAsync(webView, "Sales");

        await webView.ClickAsync("#dialog-connect .tabulator-row");
        await webView.ClickAsync("#dialog-connect .button[data-action=ok]");
        await webView.WaitUntilAsync("document.querySelector('.error-scene') !== null");

        var text = await webView.EvaluateAsync("document.querySelector('.error-scene').innerText");
        Assert.Contains("An exception was raised when connecting to the Power BI Desktop", text);
    });

    private static Task WaitForReportsAsync(WebViewControl webView, string names)
    {
        const string Rows = "[...document.querySelectorAll('#dialog-connect .tabulator-row')]";

        return webView.WaitUntilAsync($"{Rows}.map(row => row.innerText).join('|') === '{names}'");
    }
}
