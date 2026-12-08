using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBIDesktop;
using Bravo.Desktop.Tests;
using Bravo.Platform.Windows.PowerBIDesktop;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIDesktop;

// No test opens a file with its program. A function of the test stands in for the Windows shell.
public sealed class PowerBIDesktopLauncherTests : IDisposable
{
    // Longer than the five minutes that the launcher waits.
    private static readonly TimeSpan s_longerThanTheWait = TimeSpan.FromMinutes(6);

    private static readonly PowerBIDesktopReport s_otherReport = Report(1, "Budget");

    private static readonly BravoException s_listFailure = new(ErrorCode.DesktopReportsListFailed, "Windows couldn't list the processes.");

    private readonly TemporaryDirectory _directory = new();
    private readonly IPowerBIDesktopReportSource _reportSource = Substitute.For<IPowerBIDesktopReportSource>();
    private readonly FakeTimeProvider _time = new();
    private readonly List<string> _startedFiles = [];
    private readonly PowerBIDesktopLauncher _launcher;
    private readonly string _filePath;

    public PowerBIDesktopLauncherTests()
    {
        _filePath = _directory.Combine("Sales.pbix");
        File.WriteAllBytes(_filePath, []);
        _launcher = new PowerBIDesktopLauncher(_reportSource, _time, _startedFiles.Add);
    }

    public void Dispose()
    {
        _directory.Dispose();
    }

    [Fact]
    public async Task OpenFileAsync_NewInstanceLoadsTheFile_StartsTheFileAndReturnsItsReportOnceLoaded()
    {
        var loaded = Report(2, "Sales");
        GivenTheLists([s_otherReport], [s_otherReport, Report(2, null, DesktopReportConnectionMode.UnsupportedProcessNotReady)], [s_otherReport, loaded]);

        var report = await OpenFileAsync();

        Assert.Equal(loaded, report);
        Assert.Equal([_filePath], _startedFiles);
    }

    [Fact]
    public async Task OpenFileAsync_InstanceThatHadTheFileOpenBefore_IsNotTheReport()
    {
        var before = Report(1, "Sales");
        var loaded = Report(2, "Sales");
        GivenTheLists([before], [before], [before, loaded]);

        var report = await OpenFileAsync();

        Assert.Equal(loaded, report);
    }

    // For a file that it opened read-only, Power BI Desktop appends a marker in square brackets to the name.
    [Theory]
    [InlineData("Sales")]
    [InlineData("SALES")]
    [InlineData("Sales [Read-Only]")]
    public async Task OpenFileAsync_ReportNamedAfterTheFileInAnyCaseOrWithAMarker_IsTheReport(string name)
    {
        var loaded = Report(2, name);
        GivenTheLists([], [loaded]);

        var report = await OpenFileAsync();

        Assert.Equal(loaded, report);
    }

    [Theory]
    [InlineData("Untitled")]
    [InlineData("Sale")]
    [InlineData("Sales2")]
    [InlineData("Sales Q1")]
    public async Task OpenFileAsync_ReportOfAnotherName_IsIgnored(string name)
    {
        var loaded = Report(3, "Sales");
        GivenTheLists([], [Report(2, name)], [Report(2, name), loaded]);

        var report = await OpenFileAsync();

        Assert.Equal(loaded, report);
    }

    // An Analysis Services instance that loads a large model doesn't respond yet.
    [Theory]
    [InlineData(DesktopReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound)]
    [InlineData(DesktopReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound)]
    [InlineData(DesktopReportConnectionMode.UnsupportedConnectionException)]
    public async Task OpenFileAsync_AnalysisServicesInstanceNotReady_KeepsWaiting(DesktopReportConnectionMode notReady)
    {
        var loaded = Report(2, "Sales");
        GivenTheLists([], [Report(2, "Sales", notReady)], [loaded]);

        var report = await OpenFileAsync();

        Assert.Equal(loaded, report);
    }

    [Fact]
    public async Task OpenFileAsync_ReportWithALiveConnection_IsReturnedAfterTwoEqualReads()
    {
        var live = Report(2, "Sales", DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty);
        GivenTheLists([], [live]);

        var report = await OpenFileAsync();

        Assert.Equal(live, report);
        _reportSource.Received(3).GetReports();
    }

    // An Analysis Services instance that listens before it has attached the model has no database at first, like
    // the instance for a report with a live connection.
    [Fact]
    public async Task OpenFileAsync_NoDatabaseAtOneRead_KeepsWaitingUntilTheModelIsAttached()
    {
        var loaded = Report(2, "Sales");
        GivenTheLists([], [Report(2, "Sales", DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty)], [loaded]);

        var report = await OpenFileAsync();

        Assert.Equal(loaded, report);
    }

    // Closing Power BI Desktop while it loads the file is how the user stops opening it.
    [Fact]
    public async Task OpenFileAsync_NewInstanceClosesBeforeTheReport_ReturnsNull()
    {
        GivenTheLists([s_otherReport], [s_otherReport, Report(2, null, DesktopReportConnectionMode.UnsupportedProcessNotReady)], [s_otherReport]);

        var report = await OpenFileAsync();

        Assert.Null(report);
    }

    // For example, a blank report that the user opens while the file loads.
    [Fact]
    public async Task OpenFileAsync_NewInstanceOfAnotherReportCloses_KeepsWaiting()
    {
        var loaded = Report(3, "Sales");
        GivenTheLists([], [Report(2, null, DesktopReportConnectionMode.UnsupportedProcessNotReady)], [Report(2, "Untitled")], [], [loaded]);

        var report = await OpenFileAsync();

        Assert.Equal(loaded, report);
    }

    [Fact]
    public async Task OpenFileAsync_WindowsCannotStartTheProgram_ThrowsDesktopReportOpenFailedAndDoesNotWait()
    {
        GivenTheLists([s_otherReport]);
        var failure = new Win32Exception(1155);
        var launcher = new PowerBIDesktopLauncher(_reportSource, _time, _ => throw failure);

        var exception = await Assert.ThrowsAsync<BravoException>(() => launcher.OpenFileAsync(_filePath, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.DesktopReportOpenFailed, exception.Code);
        Assert.Same(failure, exception.InnerException);
        _reportSource.Received(1).GetReports();
    }

    [Fact]
    public async Task OpenFileAsync_ListFailsBeforeTheStart_ThrowsItAndStartsNothing()
    {
        _reportSource.GetReports().Returns(_ => throw s_listFailure);

        var exception = await Assert.ThrowsAsync<BravoException>(OpenFileAsync);

        Assert.Same(s_listFailure, exception);
        Assert.Empty(_startedFiles);
    }

    [Fact]
    public async Task OpenFileAsync_CanceledBeforeTheStart_StartsNothing()
    {
        using var cancellation = new CancellationTokenSource();
        _reportSource.GetReports().Returns(_ =>
        {
            cancellation.Cancel();
            return [s_otherReport];
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _launcher.OpenFileAsync(_filePath, cancellation.Token));

        Assert.Empty(_startedFiles);
    }

    [Fact]
    public async Task OpenFileAsync_ListFailsWhileTheFileLoads_IsReadAgain()
    {
        var loaded = Report(2, "Sales");
        _reportSource.GetReports().Returns(_ => [], _ => throw s_listFailure, _ => [loaded]);

        var report = await OpenFileAsync();

        Assert.Equal(loaded, report);
    }

    // The reads before and after the failure aren't consecutive, so they don't confirm the report.
    [Fact]
    public async Task OpenFileAsync_ListFailsBetweenTwoEqualReads_KeepsWaiting()
    {
        var empty = Report(2, "Sales", DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty);
        var loaded = Report(2, "Sales");
        _reportSource.GetReports().Returns(_ => [], _ => [empty], _ => throw s_listFailure, _ => [empty], _ => [loaded]);

        var report = await OpenFileAsync();

        Assert.Equal(loaded, report);
    }

    [Fact]
    public async Task OpenFileAsync_ListFailsUntilTheLimit_ThrowsDesktopReportOpenTimedOutWithTheLastFailure()
    {
        _reportSource.GetReports().Returns(_ => [], _ => throw s_listFailure);

        var exception = await Assert.ThrowsAsync<BravoException>(OpenFileAsync);

        Assert.Equal(ErrorCode.DesktopReportOpenTimedOut, exception.Code);
        Assert.Same(s_listFailure, exception.InnerException);
    }

    [Fact]
    public async Task OpenFileAsync_ReportThatNeverAppears_ThrowsDesktopReportOpenTimedOutAfterFiveMinutes()
    {
        GivenTheLists([s_otherReport], [s_otherReport, Report(2, "Untitled")]);

        var opening = _launcher.OpenFileAsync(_filePath, TestContext.Current.CancellationToken);
        Advance(TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(1));
        Assert.False(opening.IsCompleted);
        Advance(TimeSpan.FromSeconds(1));

        var exception = await Assert.ThrowsAsync<BravoException>(() => opening);
        Assert.Equal(ErrorCode.DesktopReportOpenTimedOut, exception.Code);
    }

    [Fact]
    public async Task OpenFileAsync_Canceled_StopsWaiting()
    {
        GivenTheLists([s_otherReport]);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        var opening = _launcher.OpenFileAsync(_filePath, cancellation.Token);
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening);
        Assert.Equal([_filePath], _startedFiles);
    }

    // The Windows shell opens whatever a path specifies, including a program.
    [Theory]
    [InlineData("Sales.pbix")]
    [InlineData(@"C:\Windows\System32\calc.exe")]
    public async Task OpenFileAsync_PathThatIsNotAFullyQualifiedPbixPath_ThrowsArgumentExceptionAndStartsNothing(string path)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _launcher.OpenFileAsync(path, TestContext.Current.CancellationToken));

        Assert.Empty(_startedFiles);
        _reportSource.DidNotReceive().GetReports();
    }

    // The shell would open a directory in File Explorer.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpenFileAsync_PathThatIsNotAFile_ThrowsDesktopReportOpenFailedAndStartsNothing(bool isDirectory)
    {
        var path = _directory.Combine("Budget.pbix");
        if (isDirectory)
        {
            Directory.CreateDirectory(path);
        }

        var exception = await Assert.ThrowsAsync<BravoException>(() => _launcher.OpenFileAsync(path, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.DesktopReportOpenFailed, exception.Code);
        Assert.Empty(_startedFiles);
    }

    private static PowerBIDesktopReport Report(
        int processId,
        string? name,
        DesktopReportConnectionMode connectionMode = DesktopReportConnectionMode.Supported)
    {
        return new PowerBIDesktopReport { ProcessId = processId, Name = name, ConnectionMode = connectionMode };
    }

    /// <summary>
    /// Makes the report source return <paramref name="before"/> for the list read before the file is started, and
    /// then one list of <paramref name="after"/> for each read. The last list is repeated.
    /// </summary>
    private void GivenTheLists(IReadOnlyList<PowerBIDesktopReport> before, params IReadOnlyList<PowerBIDesktopReport>[] after)
    {
        _reportSource.GetReports().Returns(before, after);
    }

    /// <summary>
    /// Opens the file, advances the clock until the launcher completes, and returns the result.
    /// </summary>
    private async Task<PowerBIDesktopReport?> OpenFileAsync()
    {
        var opening = _launcher.OpenFileAsync(_filePath, TestContext.Current.CancellationToken);
        Advance(s_longerThanTheWait, until: opening);

        return await opening;
    }

    private void Advance(TimeSpan duration, Task? until = null)
    {
        // Advance one second at a time. A timer that the launcher creates while the clock advances fires only at a
        // later call to Advance.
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
