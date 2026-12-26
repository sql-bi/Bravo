using System;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Xunit;

namespace Bravo.Tests.PowerBI.Desktop;

public sealed class ConnectDialogTests
{
    [Fact]
    public Task Show_FollowsLoadedReports() => UIThread.RunAsync(async () =>
    {
        var loadingReport = new DesktopInstance(102, 1002, 50002, "Untitled - Power BI Desktop");
        var sales = new DesktopInstance(100, 1000, 50000, "Sales");
        var budget = new DesktopInstance(101, 1001, 50001, "Budget & <b>Forecast</b>");
        var instanceDiscovery = new FakeDesktopInstanceDiscovery(sales, budget, loadingReport);
        await using var fixture = await MainFormFixture.StartAsync(instanceDiscovery: instanceDiscovery);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();

        await webView.ClickAsync(".quick-attach-pbi");
        await webView.WaitForReportsAsync("Budget & <b>Forecast</b>|Sales");
        instanceDiscovery.Instances = [sales];

        await webView.WaitForReportsAsync("Sales");
    });

    [Fact]
    public Task Show_KeepsSelectionWhileAnotherReportLoads() => UIThread.RunAsync(async () =>
    {
        const string ReadLists = "performance.getEntriesByType('resource').filter(e => e.name.endsWith('/reports'))";
        var sales = new DesktopInstance(100, 1000, 50000, "Sales");
        var instanceDiscovery = new FakeDesktopInstanceDiscovery(sales);
        await using var fixture = await MainFormFixture.StartAsync(instanceDiscovery: instanceDiscovery);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        await webView.ClickAsync(".quick-attach-pbi");
        await webView.WaitForReportsAsync("Sales");
        await webView.ClickAsync("#dialog-connect .tabulator-row");

        instanceDiscovery.Instances = [sales, new DesktopInstance(102, 1002, 50002, "Untitled - Power BI Desktop")];
        await webView.ExecuteScriptAsync("performance.clearResourceTimings()");
        await webView.WaitUntilAsync($"{ReadLists}.length > 0");

        Assert.Equal("1", await webView.ExecuteScriptAsync("document.querySelectorAll('.row-active').length"));
    });

    [Fact]
    public Task Open_ShowsProblemOfReport() => UIThread.RunAsync(async () =>
    {
        var instanceDiscovery = new FakeDesktopInstanceDiscovery(new DesktopInstance(100, 1000, 50000, "Sales"));
        var engineClient = new FakeDesktopEngineClient
        {
            DaxModel = DesktopReportErrors.ConnectionFailed(new InvalidOperationException()),
        };
        await using var fixture = await MainFormFixture.StartAsync(
            instanceDiscovery: instanceDiscovery,
            engineClient: engineClient);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();

        await webView.OpenReportAsync("Sales");

        var text = await webView.ReadTextAsync(".error-scene");
        Assert.Contains("An exception was raised when connecting to the Power BI Desktop", text);
    });
}
