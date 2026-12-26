using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Desktop;

public sealed class DesktopFileOpenerTests
{
    private const string BlankTitle = "Untitled - Power BI Desktop";

    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery = new();

    [Theory]
    [InlineData("Sales")]
    [InlineData("Sales - Power BI Desktop")]
    [InlineData("Sales [Read-Only] - Power BI Desktop")]
    public async Task OpenAsync_ReturnsLoadedReport(string title)
    {
        _instanceDiscovery.Instances = [new DesktopInstance(100, 1000, 50000, title)];

        var report = await OpenAsync(new DesktopLaunch(ProcessId: 100));

        Assert.Equal("1000-50000", report.Value.Id);
        Assert.StartsWith("Sales", report.Value.Name);
    }

    [Fact]
    public async Task OpenAsync_ReturnsNewCopyOfOpenFile()
    {
        _instanceDiscovery.Instances =
        [
            new DesktopInstance(100, 1000, 50000, "Sales"),
            new DesktopInstance(101, 1001, 50001, "Sales"),
        ];

        var report = await OpenAsync(new DesktopLaunch(ProcessId: 101));

        Assert.Equal("1001-50001", report.Value.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(101)]
    public async Task OpenAsync_WaitsUntilReportHasLoaded(int? processId)
    {
        var earlierReport = new DesktopInstance(100, 1000, 50000, "Sales");
        _instanceDiscovery.Instances = [earlierReport];

        var opening = OpenAsync(
            new DesktopLaunch(processId),
            onLaunch: () => _instanceDiscovery.StartingProcessIds = [101]);
        await AssertStillWaitingAsync(opening);
        // Power BI Desktop also shows this title while it asks the user something, or if it can't open the file.
        _instanceDiscovery.Instances = [earlierReport, new DesktopInstance(101, 1001, 50001, BlankTitle)];
        await AssertStillWaitingAsync(opening);
        _instanceDiscovery.Instances = [earlierReport, new DesktopInstance(101, 1001, 50001, "Sales")];

        Assert.Equal("1001-50001", (await opening).Value.Id);
    }

    [Fact]
    public async Task OpenAsync_FollowsFileHandedOverToOtherProcess()
    {
        var earlierReport = new DesktopInstance(100, 1000, 50000, "Sales");
        _instanceDiscovery.Instances = [earlierReport];
        _instanceDiscovery.StartingProcessIds = [101];

        var opening = OpenAsync(new DesktopLaunch(ProcessId: 101));
        await AssertStillWaitingAsync(opening);
        _instanceDiscovery.StartingProcessIds = [102];
        await AssertStillWaitingAsync(opening);
        _instanceDiscovery.StartingProcessIds = [];
        _instanceDiscovery.Instances = [earlierReport, new DesktopInstance(102, 1002, 50002, "Sales")];

        Assert.Equal("1002-50002", (await opening).Value.Id);
    }

    [Theory]
    [InlineData(null, "Sales Q1")]
    [InlineData(null, "Sales [Q1]")]
    [InlineData(null, "Big Sales")]
    [InlineData(101, "Sales")]
    public async Task OpenAsync_IgnoresOtherReportThatOpensMeanwhile(int? processId, string title)
    {
        var loadingReport = new DesktopInstance(101, 1001, 50001, BlankTitle);
        var otherReport = new DesktopInstance(102, 1002, 50002, title);

        var opening = OpenAsync(
            new DesktopLaunch(processId),
            onLaunch: () => _instanceDiscovery.Instances = [otherReport, loadingReport]);
        await AssertStillWaitingAsync(opening);
        _instanceDiscovery.Instances = [otherReport, new DesktopInstance(101, 1001, 50001, "Sales")];

        Assert.Equal("1001-50001", (await opening).Value.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(101)]
    public async Task OpenAsync_EndsWhenPowerBIDesktopCloses(int? processId)
    {
        var otherReport = new DesktopInstance(100, 1000, 50000, "Budget");
        _instanceDiscovery.Instances = [otherReport];

        var opening = OpenAsync(
            new DesktopLaunch(processId),
            onLaunch: () => _instanceDiscovery.StartingProcessIds = [101]);
        await AssertStillWaitingAsync(opening);
        _instanceDiscovery.StartingProcessIds = [];

        Assert.Same(DesktopReportErrors.ReportClosed, (await opening).Error);
    }

    [Fact]
    public async Task OpenAsync_EndsAfterTimeout()
    {
        _instanceDiscovery.StartingProcessIds = [100];

        var report = await OpenAsync(
            new DesktopLaunch(ProcessId: 100),
            timeout: TimeSpan.FromMilliseconds(100));

        Assert.Same(DesktopReportErrors.OpenTimedOut, report.Error);
    }

    [Fact]
    public async Task OpenAsync_StopsWaitingWhenCanceled()
    {
        _instanceDiscovery.StartingProcessIds = [100];
        using var cancellation = new CancellationTokenSource();

        var opening = OpenAsync(
            new DesktopLaunch(ProcessId: 100),
            cancellationToken: cancellation.Token);
        await AssertStillWaitingAsync(opening);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening);
    }

    [Fact]
    public async Task OpenAsync_ReturnsErrorOfLaunch()
    {
        var report = await OpenAsync(DesktopReportErrors.NotInstalled);

        Assert.Same(DesktopReportErrors.NotInstalled, report.Error);
    }

    [Fact]
    public void Timeout_IsFiveMinutes()
    {
        var launcher = new FakeDesktopLauncher(DesktopReportErrors.NotInstalled);

        var opener = new DesktopFileOpener(launcher, _instanceDiscovery);

        Assert.Equal(TimeSpan.FromMinutes(5), opener.Timeout);
    }

    private static async Task AssertStillWaitingAsync(Task opening)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);

        Assert.False(opening.IsCompleted);
    }

    private Task<Result<DesktopReport>> OpenAsync(
        Result<DesktopLaunch> launch,
        Action? onLaunch = null,
        TimeSpan? timeout = null,
        CancellationToken? cancellationToken = null)
    {
        var launcher = new FakeDesktopLauncher(launch)
        {
            OnLaunch = onLaunch,
        };
        var opener = new DesktopFileOpener(launcher, _instanceDiscovery)
        {
            PollingInterval = TimeSpan.FromMilliseconds(10),
            Timeout = timeout ?? TimeSpan.FromSeconds(30),
        };

        return opener.OpenAsync("Sales.pbix", cancellationToken ?? TestContext.Current.CancellationToken);
    }
}
