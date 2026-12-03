using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Desktop;

public sealed class DesktopReportOpeningTests
{
    // A full path on Windows and on Linux alike: on Linux, the backslash of C:\Reports\Sales.pbix is not a
    // separator, and the file name would be the whole path.
    private static readonly string s_filePath = Path.Join(Path.GetTempPath(), "Sales.pbix");

    // Longer than the five minutes that the opening waits.
    private static readonly TimeSpan s_longerThanTheWait = TimeSpan.FromMinutes(6);

    private static readonly DesktopReport s_otherReport = Report(1, "Budget");

    private static readonly BravoException s_listFailure =
        new(ErrorCode.DesktopReportsListFailed, "Windows did not list the processes.");

    private readonly IDesktopReportSource _source = Substitute.For<IDesktopReportSource>();
    private readonly IDesktopFileLauncher _launcher = Substitute.For<IDesktopFileLauncher>();
    private readonly FakeTimeProvider _time = new();
    private readonly DesktopReportOpening _opening;

    public DesktopReportOpeningTests()
    {
        _opening = new DesktopReportOpening(_source, _launcher, _time);
    }

    [Fact]
    public async Task OpenAsync_InstanceThatLoadsTheFile_OpensTheFileAndReturnsTheReportOnceLoaded()
    {
        var loaded = Report(2, "Sales");
        GivenTheLists(
            [s_otherReport],
            [s_otherReport, Report(2, null, DesktopReportConnectionMode.UnsupportedProcessNotReady)],
            [s_otherReport, loaded]);

        var report = await OpenAsync();

        Assert.Equal(loaded, report);
        _launcher.Received(1).Open(s_filePath);
    }

    [Fact]
    public async Task OpenAsync_InstanceThatHadTheFileOpenBefore_IsNotTheReport()
    {
        var before = Report(1, "Sales");
        var loaded = Report(2, "Sales");
        GivenTheLists([before], [before], [before, loaded]);

        var report = await OpenAsync();

        Assert.Equal(loaded, report);
    }

    [Theory]
    [InlineData("Sales")]
    [InlineData("SALES")]
    [InlineData("Sales [Read-Only]")]
    public async Task OpenAsync_ReportWhoseNameIsTheFileNameAloneOrWithAMarker_IsTheReport(string name)
    {
        var loaded = Report(2, name);
        GivenTheLists([], [loaded]);

        var report = await OpenAsync();

        Assert.Equal(loaded, report);
    }

    [Theory]
    [InlineData("Untitled")]
    [InlineData("Sale")]
    [InlineData("Sales2")]
    [InlineData("Sales Q1")]
    public async Task OpenAsync_ReportOfAnotherName_IsWaitedPast(string name)
    {
        var loaded = Report(3, "Sales");
        GivenTheLists([], [Report(2, name)], [Report(2, name), loaded]);

        var report = await OpenAsync();

        Assert.Equal(loaded, report);
    }

    [Theory]
    [InlineData(DesktopReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound)]
    [InlineData(DesktopReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound)]
    [InlineData(DesktopReportConnectionMode.UnsupportedConnectionException)]
    public async Task OpenAsync_ReportWhoseEngineIsNotReady_IsWaitedFor(DesktopReportConnectionMode notReady)
    {
        var loaded = Report(2, "Sales");
        GivenTheLists([], [Report(2, "Sales", notReady)], [loaded]);

        var report = await OpenAsync();

        Assert.Equal(loaded, report);
    }

    [Fact]
    public async Task OpenAsync_ReportWithALiveConnection_IsReturnedWithItsConnectionMode()
    {
        var live = Report(2, "Sales", DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty);
        GivenTheLists([], [live]);

        var report = await OpenAsync();

        Assert.Equal(live, report);
    }

    // An engine that listens before it has attached the model has no database at first, as the engine of a report
    // with a live connection
    [Fact]
    public async Task OpenAsync_EngineWithoutADatabaseAtOneRead_IsWaitedForUntilItHasTheModel()
    {
        var loaded = Report(2, "Sales");
        GivenTheLists([], [Report(2, "Sales", DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty)], [loaded]);

        var report = await OpenAsync();

        Assert.Equal(loaded, report);
    }

    [Fact]
    public async Task OpenAsync_InstanceThatClosesBeforeTheReport_ReturnsNoReport()
    {
        GivenTheLists(
            [s_otherReport],
            [s_otherReport, Report(2, null, DesktopReportConnectionMode.UnsupportedProcessNotReady)],
            [s_otherReport]);

        var report = await OpenAsync();

        Assert.Null(report);
    }

    [Fact]
    public async Task OpenAsync_InstanceOfAnotherReportThatCloses_IsWaitedPast()
    {
        var loaded = Report(3, "Sales");
        GivenTheLists(
            [],
            [Report(2, null, DesktopReportConnectionMode.UnsupportedProcessNotReady)],
            [Report(2, "Untitled")],
            [],
            [loaded]);

        var report = await OpenAsync();

        Assert.Equal(loaded, report);
    }

    [Fact]
    public async Task OpenAsync_LauncherThatFails_FailsWithItsErrorAndDoesNotWait()
    {
        GivenTheLists([s_otherReport]);
        var failure = new BravoException(ErrorCode.DesktopReportOpenFailed, "The file does not exist.");
        _launcher.When(launcher => launcher.Open(s_filePath)).Do(_ => throw failure);

        var exception = await Assert.ThrowsAsync<BravoException>(OpenAsync);

        Assert.Same(failure, exception);
        _source.Received(1).GetReports();
    }

    [Fact]
    public async Task OpenAsync_ListThatFailsBeforeTheFileIsOpened_FailsWithItsErrorAndOpensNothing()
    {
        _source.GetReports().Returns(_ => throw s_listFailure);

        var exception = await Assert.ThrowsAsync<BravoException>(OpenAsync);

        Assert.Same(s_listFailure, exception);
        _launcher.DidNotReceiveWithAnyArgs().Open(default!);
    }

    [Fact]
    public async Task OpenAsync_ListThatFailsWhileTheFileLoads_IsReadAgain()
    {
        var loaded = Report(2, "Sales");
        _source.GetReports().Returns(_ => [], _ => throw s_listFailure, _ => [loaded]);

        var report = await OpenAsync();

        Assert.Equal(loaded, report);
    }

    [Fact]
    public async Task OpenAsync_ListThatFailsUntilTheLimit_FailsWithDesktopReportOpenTimedOutAndTheLastFailure()
    {
        _source.GetReports().Returns(_ => [], _ => throw s_listFailure);

        var exception = await Assert.ThrowsAsync<BravoException>(OpenAsync);

        Assert.Equal(ErrorCode.DesktopReportOpenTimedOut, exception.Code);
        Assert.Same(s_listFailure, exception.InnerException);
    }

    [Fact]
    public async Task OpenAsync_ReportThatDoesNotAppear_FailsWithDesktopReportOpenTimedOutAfterFiveMinutes()
    {
        GivenTheLists([s_otherReport], [s_otherReport, Report(2, "Untitled")]);

        var opening = _opening.OpenAsync(s_filePath, TestContext.Current.CancellationToken);
        Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(1));
        Assert.False(opening.IsCompleted);
        Advance(TimeSpan.FromSeconds(1));

        var exception = await Assert.ThrowsAsync<BravoException>(() => opening);
        Assert.Equal(ErrorCode.DesktopReportOpenTimedOut, exception.Code);
    }

    [Fact]
    public async Task OpenAsync_Cancelled_StopsWaiting()
    {
        GivenTheLists([s_otherReport]);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        var opening = _opening.OpenAsync(s_filePath, cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening);
    }

    private static DesktopReport Report(
        int processId,
        string? name,
        DesktopReportConnectionMode connectionMode = DesktopReportConnectionMode.Supported)
    {
        return new DesktopReport { ProcessId = processId, Name = name, ConnectionMode = connectionMode };
    }

    /// <summary>
    /// Gives the source the list before the file is opened, then one list for each time that it is read again;
    /// the last list is repeated.
    /// </summary>
    private void GivenTheLists(IReadOnlyList<DesktopReport> before, params IReadOnlyList<DesktopReport>[] after)
    {
        _source.GetReports().Returns(before, after);
    }

    /// <summary>
    /// Opens <see cref="s_filePath"/>, moves the clock until the opening ends, and returns its result.
    /// </summary>
    private async Task<DesktopReport?> OpenAsync()
    {
        var opening = _opening.OpenAsync(s_filePath, TestContext.Current.CancellationToken);
        Advance(s_longerThanTheWait, until: opening);

        return await opening;
    }

    private void Advance(TimeSpan duration, Task? until = null)
    {
        // One second at a time: a timer that the opening creates while the clock moves fires only at a later call
        // of Advance.
        var step = TimeSpan.FromSeconds(1);
        for (var elapsed = TimeSpan.Zero; elapsed < duration; elapsed += step)
        {
            if (until is { IsCompleted: true })
            {
                return;
            }

            _time.Advance(step);
        }
    }
}
