using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBIDesktop;
using Bravo.Platform.Windows.PowerBIDesktop;
using Microsoft.AnalysisServices;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIDesktop;

// No test connects to an Analysis Services instance. A function of the test stands in for the connection, and the
// only real connection attempt goes to a loopback port that the test opened.
public sealed class PowerBIDesktopReportSourceTests
{
    private static readonly IPEndPoint s_endPoint = new(IPAddress.Loopback, 51000);

    private readonly RecordingLogger<PowerBIDesktopReportSource> _logger = new();

    // The data sources that the source connected to.
    private readonly ConcurrentQueue<string> _dataSources = new();

    [Theory]
    [InlineData("127.0.0.1", "127.0.0.1:51000")]
    [InlineData("::1", "localhost:51000")]
    public void GetReports_AnalysisServicesInstanceWithOneDatabase_IsSupportedAtLocalhostAndItsPort(string address, string dataSource)
    {
        var instance = Instance("Sales", new IPEndPoint(IPAddress.Parse(address), 51000));
        var source = CreateSource([instance], (CompatibilityMode.PowerBI, ["8f3c1d2e"]));

        var report = Assert.Single(source.GetReports());

        var expected = new PowerBIDesktopReport
        {
            ProcessId = 9188,
            Name = "Sales",
            ServerName = "localhost:51000",
            DatabaseName = "8f3c1d2e",
            ConnectionMode = DesktopReportConnectionMode.Supported,
        };
        Assert.Equal(expected, report);
        Assert.Equal([dataSource], _dataSources);
    }

    // While Power BI Desktop starts, it gets its window title, then its Analysis Services instance, then the listener.
    [Theory]
    [InlineData(null, 35600, true, DesktopReportConnectionMode.UnsupportedProcessNotReady)]
    [InlineData("Sales", null, false, DesktopReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound)]
    [InlineData("Sales", 35600, false, DesktopReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound)]
    public void GetReports_InstanceThatLacksAPart_HasTheModeOfTheFirstMissingPartAndIsNotProbed(
        string? reportName,
        int? analysisServicesProcessId,
        bool listens,
        DesktopReportConnectionMode expected)
    {
        var instance = new PowerBIDesktopInstance
        {
            ProcessId = 9188,
            ReportName = reportName,
            AnalysisServicesProcessId = analysisServicesProcessId,
            AnalysisServicesEndPoint = listens ? s_endPoint : null,
        };
        var source = CreateSource([instance], (CompatibilityMode.PowerBI, ["8f3c1d2e"]));

        var report = Assert.Single(source.GetReports());

        Assert.Equal(new PowerBIDesktopReport { ProcessId = 9188, Name = reportName, ConnectionMode = expected }, report);
        Assert.Empty(_dataSources);
    }

    // An Analysis Services instance for a report with a live connection has no database.
    [Theory]
    [InlineData(CompatibilityMode.AnalysisServices, 1, DesktopReportConnectionMode.UnsupportedAnalysisServicesCompatibilityMode)]
    [InlineData(CompatibilityMode.Excel, 1, DesktopReportConnectionMode.UnsupportedAnalysisServicesCompatibilityMode)]
    [InlineData(CompatibilityMode.Unknown, 1, DesktopReportConnectionMode.UnsupportedAnalysisServicesCompatibilityMode)]
    [InlineData(CompatibilityMode.PowerBI, 0, DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty)]
    [InlineData(CompatibilityMode.PowerBI, 2, DesktopReportConnectionMode.UnsupportedDatabaseCollectionUnexpectedCount)]
    public void GetReports_AnalysisServicesInstanceThatIsNotUsable_HasTheModeThatSaysWhy(
        CompatibilityMode compatibilityMode,
        int databaseCount,
        DesktopReportConnectionMode expected)
    {
        var databaseNames = Enumerable.Repeat("8f3c1d2e", databaseCount).ToList();
        var source = CreateSource([Instance("Sales", s_endPoint)], (compatibilityMode, databaseNames));

        var report = Assert.Single(source.GetReports());

        Assert.Equal(new PowerBIDesktopReport { ProcessId = 9188, Name = "Sales", ConnectionMode = expected }, report);
    }

    // The web UI reads the list every 10 seconds, so a failure is information, not a warning, which would also go to
    // the Event Log at every read.
    [Fact]
    public void GetReports_ConnectionFailsAtEveryRead_IsConnectionExceptionWithOneInformationRecord()
    {
        var failure = new InvalidOperationException("The Analysis Services instance didn't respond.");
        var source = new PowerBIDesktopReportSource(_logger, () => [Instance("Sales", s_endPoint)], _ => throw failure);

        _ = source.GetReports();
        var report = Assert.Single(source.GetReports());

        Assert.Equal(new PowerBIDesktopReport { ProcessId = 9188, Name = "Sales", ConnectionMode = DesktopReportConnectionMode.UnsupportedConnectionException }, report);
        var record = Assert.Single(_logger.Records);
        Assert.Equal((LogLevel.Information, 1), (record.Level, record.EventId.Id));
        Assert.Same(failure, record.Exception);
    }

    // When Process.GetProcessesByName can't take a process snapshot, it throws InvalidOperationException with a
    // Win32Exception as the inner exception.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GetReports_WindowsCannotListTheInstances_ThrowsDesktopReportsListFailed(bool isProcessSnapshot)
    {
        var error = new Win32Exception(1450);
        Exception failure = isProcessSnapshot ? new InvalidOperationException("Couldn't get process information.", error) : error;
        var source = new PowerBIDesktopReportSource(_logger, () => throw failure, _ => throw new UnreachableException());

        var exception = Assert.Throws<BravoException>(source.GetReports);

        Assert.Equal(ErrorCode.DesktopReportsListFailed, exception.Code);
        Assert.Same(failure, exception.InnerException);
    }

    [Fact]
    public void GetReports_InvalidOperationWithoutAWin32Error_IsNotChanged()
    {
        var failure = new InvalidOperationException("Not a Windows error.");
        var source = new PowerBIDesktopReportSource(_logger, () => throw failure, _ => throw new UnreachableException());

        var exception = Assert.Throws<InvalidOperationException>(source.GetReports);

        Assert.Same(failure, exception);
    }

    // An Analysis Services instance that doesn't respond delays the list by one connect timeout, however many
    // instances are running.
    [Fact]
    public void GetReports_SeveralInstances_ProbesThemInParallel()
    {
        using var barrier = new Barrier(2);
        PowerBIDesktopInstance[] instances = [Instance("Sales", s_endPoint), Instance("Budget", new IPEndPoint(IPAddress.Loopback, 52000)) with { ProcessId = 9189 }];
        var source = new PowerBIDesktopReportSource(
            _logger,
            () => instances,
            _ => barrier.SignalAndWait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)
                ? (CompatibilityMode.PowerBI, ["8f3c1d2e"])
                : throw new TimeoutException("The other probe didn't run at the same time."));

        var reports = source.GetReports();

        Assert.All(reports, report => Assert.Equal(DesktopReportConnectionMode.Supported, report.ConnectionMode));
    }

    // Without a connect timeout the client library would wait without limit, and so would the list.
    [Fact]
    public async Task ReadServer_ListenerThatNeverResponds_GivesUp()
    {
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        var dataSource = silent.LocalEndpoint.ToString()!;

        var reading = Task.Run(() => PowerBIDesktopReportSource.ReadServer(dataSource), TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<ConnectionException>(() => reading.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
    }

    private static PowerBIDesktopInstance Instance(string? reportName, IPEndPoint endPoint)
    {
        return new PowerBIDesktopInstance
        {
            ProcessId = 9188,
            ReportName = reportName,
            AnalysisServicesProcessId = 35600,
            AnalysisServicesEndPoint = endPoint,
        };
    }

    private PowerBIDesktopReportSource CreateSource(
        IReadOnlyList<PowerBIDesktopInstance> instances,
        (CompatibilityMode CompatibilityMode, IReadOnlyList<string> DatabaseNames) server)
    {
        return new PowerBIDesktopReportSource(_logger, () => instances, dataSource =>
        {
            _dataSources.Enqueue(dataSource);
            return server;
        });
    }
}
