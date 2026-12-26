using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Desktop;

public sealed class DesktopReportProviderTests
{
    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery =
        new(new DesktopInstance(100, 1000, 50000, "Sales"));
    private readonly DesktopReportProvider _provider;

    public DesktopReportProviderTests()
    {
        _provider = new DesktopReportProvider(_engineClient, _instanceDiscovery);
    }

    [Fact]
    public async Task FindReportAsync_ReturnsReportOfServer()
    {
        _instanceDiscovery.Instances =
        [
            new DesktopInstance(100, 1000, 50000, "Sales"),
            new DesktopInstance(101, 1001, 50001, "Budget"),
        ];

        var report = await _provider.FindReportAsync("localhost:50001", TestContext.Current.CancellationToken);

        Assert.Equal(new DesktopReport("1001-50001", "Budget", IsLoading: false), report.Value);
    }

    [Fact]
    public async Task FindReportAsync_ReturnsReportThatIsLoading()
    {
        _engineClient.HasModel = false;
        _instanceDiscovery.Instances = [new DesktopInstance(100, 1000, 50000, "Untitled - Power BI Desktop")];

        var report = await _provider.FindReportAsync("localhost:50000", TestContext.Current.CancellationToken);

        Assert.Equal(new DesktopReport("1000-50000", "Untitled", IsLoading: true), report.Value);
    }

    [Theory]
    [InlineData("localhost:50001")]
    [InlineData("localhost:50000;Timeout=1")]
    public async Task FindReportAsync_ReturnsReportClosedForUnknownEngine(string server)
    {
        var report = await _provider.FindReportAsync(server, TestContext.Current.CancellationToken);

        Assert.Same(DesktopReportErrors.ReportClosed, report.Error);
    }

    [Theory]
    [InlineData("pbiazure://api.powerbi.com")]
    [InlineData("powerbi://api.powerbi.com/v1.0/myorg/Sales")]
    [InlineData(@"SERVER\TABULAR")]
    [InlineData("localhost")]
    public async Task FindReportAsync_ReturnsLiveConnectionForOtherServer(string server)
    {
        var report = await _provider.FindReportAsync(server, TestContext.Current.CancellationToken);

        Assert.Same(DesktopReportErrors.LiveConnection, report.Error);
    }

    [Fact]
    public async Task GetDaxModelAsync_ReturnsModelOfReport()
    {
        var daxModel = await _provider.GetDaxModelAsync("1000-50000", TestContext.Current.CancellationToken);

        Assert.Same(_engineClient.DaxModel.Value, daxModel.Value);
    }

    [Theory]
    [InlineData("1000-50001")]
    [InlineData("1001-50000")]
    [InlineData("localhost:50000")]
    public async Task GetDaxModelAsync_ReturnsReportClosedForUnknownReport(string reportId)
    {
        var daxModel = await _provider.GetDaxModelAsync(reportId, TestContext.Current.CancellationToken);

        Assert.Same(DesktopReportErrors.ReportClosed, daxModel.Error);
        Assert.False(_engineClient.ExtractionStarted.IsCompleted);
    }

    [Theory]
    [InlineData("Sales", false, "Sales", false)]
    [InlineData("Untitled - Power BI Desktop", true, "Untitled", false)]
    [InlineData("Untitled - Power BI Desktop", false, "Untitled", true)]
    [InlineData("Sales [Read-Only] - Power BI Desktop", false, "Sales [Read-Only]", false)]
    [InlineData("", false, "localhost:50000", true)]
    public async Task GetReportsAsync_ReturnsOpenReport(string title, bool hasModel, string name, bool isLoading)
    {
        _engineClient.HasModel = hasModel;
        _instanceDiscovery.Instances = [new DesktopInstance(100, 1000, 50000, title)];

        var reports = await _provider.GetReportsAsync(TestContext.Current.CancellationToken);

        Assert.Equal([new DesktopReport("1000-50000", name, isLoading)], reports);
    }

    [Fact]
    public async Task GetReportsAsync_AsksAllInstancesAtOnce()
    {
        var instances = Enumerable
            .Range(1, 3)
            .Select(number => new DesktopInstance(
                100 + number,
                1000 + number,
                50000 + number,
                $"Untitled {number} - Power BI Desktop"))
            .ToArray();
        var engineClient = new SlowDesktopEngineClient(expectedCalls: instances.Length);
        var provider = new DesktopReportProvider(engineClient, new FakeDesktopInstanceDiscovery(instances));

        var reports = await provider.GetReportsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Untitled 1", "Untitled 2", "Untitled 3"], reports.Select(report => report.Name));
    }

    /// <summary>
    /// Answers only once it has been asked about every instance, so a provider that waits for one answer before it asks
    /// for the next gets none.
    /// </summary>
    private sealed class SlowDesktopEngineClient(int expectedCalls) : IDesktopEngineClient
    {
        private readonly TaskCompletionSource _allCallsArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly int _expectedCalls = expectedCalls;
        private int _calls;

        public Task<Result<Dax.Metadata.Model>> GetDaxModelAsync(
            DesktopInstance instance,
            CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public async Task<bool> HasModelAsync(DesktopInstance instance, CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _calls) == _expectedCalls)
            {
                _allCallsArrived.SetResult();
            }

            await _allCallsArrived.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

            return true;
        }
    }
}
