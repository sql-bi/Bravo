using System;
using System.Net;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBIDesktop;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Desktop;

public sealed class DesktopReportSourceTests
{
    private static readonly DesktopEngineState s_oneDatabase = new(DesktopReportConnectionMode.Supported, "8f3c1d2e");

    private readonly RecordingLogger<DesktopReportSource> _logger = new();

    [Fact]
    public void FromInstance_InstanceWhoseEngineHoldsOneDatabase_IsSupportedAtLocalhostAndThePortWithTheDatabase()
    {
        var source = new DesktopReportSource((port, address) => port == 51000 && IPAddress.Loopback.Equals(address) ? s_oneDatabase : throw new ArgumentOutOfRangeException(nameof(port)), _logger);
        var instance = new PowerBIDesktopInstance { ProcessId = 9188, ReportName = "Sales", EngineProcessId = 35600, Port = 51000, Address = IPAddress.Loopback };

        var report = source.FromInstance(instance);

        var expected = new DesktopReport
        {
            ProcessId = 9188,
            Name = "Sales",
            ServerName = "localhost:51000",
            DatabaseName = "8f3c1d2e",
            ConnectionMode = DesktopReportConnectionMode.Supported,
        };
        Assert.Equal(expected, report);
    }

    // While Power BI Desktop starts it has an engine before it has a window with a title.
    [Fact]
    public void FromInstance_InstanceWithoutAName_IsNotReadyWhateverElseItHas()
    {
        var source = new DesktopReportSource((_, _) => s_oneDatabase, _logger);
        var instance = new PowerBIDesktopInstance { ProcessId = 9188, EngineProcessId = 35600, Port = 51000 };

        var report = source.FromInstance(instance);

        var expected = new DesktopReport { ProcessId = 9188, ConnectionMode = DesktopReportConnectionMode.UnsupportedProcessNotReady };
        Assert.Equal(expected, report);
    }

    [Fact]
    public void FromInstance_InstanceWithoutAnEngine_SaysThatTheEngineWasNotFound()
    {
        var source = new DesktopReportSource((_, _) => s_oneDatabase, _logger);
        var instance = new PowerBIDesktopInstance { ProcessId = 9188, ReportName = "Starting" };

        var report = source.FromInstance(instance);

        Assert.Equal(DesktopReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound, report.ConnectionMode);
        Assert.Null(report.ServerName);
    }

    [Fact]
    public void FromInstance_InstanceWhoseEngineHasNoPort_SaysThatTheConnectionWasNotFound()
    {
        var source = new DesktopReportSource((_, _) => s_oneDatabase, _logger);
        var instance = new PowerBIDesktopInstance { ProcessId = 9188, ReportName = "Sales", EngineProcessId = 35600 };

        var report = source.FromInstance(instance);

        Assert.Equal(DesktopReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound, report.ConnectionMode);
        Assert.Null(report.ServerName);
    }

    // The engine of a report with a live connection holds no database: the model is on another server.
    [Fact]
    public void FromInstance_InstanceWhoseEngineHoldsNoDatabase_HasTheModeOfTheEngineAndNoServer()
    {
        var empty = new DesktopEngineState(DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty, null);
        var source = new DesktopReportSource((_, _) => empty, _logger);
        var instance = new PowerBIDesktopInstance { ProcessId = 9188, ReportName = "Live", EngineProcessId = 35600, Port = 51000 };

        var report = source.FromInstance(instance);

        var expected = new DesktopReport
        {
            ProcessId = 9188,
            Name = "Live",
            ConnectionMode = DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty,
        };
        Assert.Equal(expected, report);
    }

    // The web UI asks for the list every 10 seconds: an exception that left the list would be an error log record
    // and a telemetry exception at every request.
    [Fact]
    public void FromInstance_ConnectionToTheEngineThatFails_IsAModeOfTheReportAndAnInformationLogRecord()
    {
        var source = new DesktopReportSource((_, _) => throw new InvalidOperationException("The engine did not answer."), _logger);
        var instance = new PowerBIDesktopInstance { ProcessId = 9188, ReportName = "Sales", EngineProcessId = 35600, Port = 51000 };

        var report = source.FromInstance(instance);

        Assert.Equal(DesktopReportConnectionMode.UnsupportedConnectionException, report.ConnectionMode);
        Assert.Null(report.ServerName);
        Assert.Equal([(LogLevel.Information, new EventId(1, "LogEngineNotRead"))], _logger.Entries);
    }
}
