using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Desktop;

public sealed class DesktopReportProviderTests
{
    [Fact]
    public async Task GetReportsAsync_ReturnsNoReportsWithoutInstances()
    {
        var provider = new DesktopReportProvider(new NullDesktopInstanceDiscovery());

        var reports = await provider.GetReportsAsync(TestContext.Current.CancellationToken);

        Assert.Empty(reports);
    }

    [Fact]
    public async Task GetReportsAsync_WaitsForSlowInstancesInParallel()
    {
        using var listener = new TcpListener(IPAddress.Loopback, port: 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var instances = new[] { "Sales", "Budget", "Stock", "Untitled - Power BI Desktop" }
            .Select(title => new DesktopInstance(port, title))
            .ToArray();
        var provider = new DesktopReportProvider(new FakeDesktopInstanceDiscovery(instances));
        var stopwatch = Stopwatch.StartNew();

        var reports = await provider.GetReportsAsync(TestContext.Current.CancellationToken);

        // Waiting for one after the other would take eight seconds.
        Assert.InRange(stopwatch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(6));
        Assert.Equal(["Sales", "Budget", "Stock"], reports.Select(report => report.Name));
        Assert.All(reports, report => Assert.Equal($"localhost:{port}", report.Server));
    }
}
