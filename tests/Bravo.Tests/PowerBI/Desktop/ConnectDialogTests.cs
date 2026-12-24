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
        var loadingReport = new DesktopInstance(1002, 50002, "Untitled - Power BI Desktop");
        var sales = new DesktopInstance(1000, 50000, "Sales");
        var budget = new DesktopInstance(1001, 50001, "Budget & <b>Forecast</b>");
        var instanceDiscovery = new FakeDesktopInstanceDiscovery(sales, budget, loadingReport);
        await using var fixture = await MainFormFixture.StartAsync(instanceDiscovery: instanceDiscovery);
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();

        await webView.ClickAsync(".quick-attach-pbi");
        await webView.WaitForReportsAsync("Budget & <b>Forecast</b>|Sales");
        instanceDiscovery.Instances = [sales];

        await webView.WaitForReportsAsync("Sales");
    });
}
