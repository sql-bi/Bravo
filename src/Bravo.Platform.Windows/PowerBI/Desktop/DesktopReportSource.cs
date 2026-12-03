using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Net;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBIDesktop;
using Microsoft.Extensions.Logging;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

/// <summary>
/// Lists the reports of the running instances of Power BI Desktop.
/// </summary>
/// <remarks>
/// Every call reads the processes and the TCP listeners of the computer again, and connects to the Analysis
/// Services engine of each instance: nothing is kept between two calls.
/// </remarks>
public sealed partial class DesktopReportSource : IDesktopReportSource
{
    private readonly Func<int, IPAddress?, DesktopEngineState> _probeEngine;
    private readonly ILogger<DesktopReportSource> _logger;

    public DesktopReportSource(ILogger<DesktopReportSource> logger)
        : this(DesktopEngineProbe.Probe, logger)
    {
    }

    // For tests: they pass what a connection to the engine on a port of a loopback address finds, in place of the connection.
    internal DesktopReportSource(Func<int, IPAddress?, DesktopEngineState> probeEngine, ILogger<DesktopReportSource> logger)
    {
        _probeEngine = probeEngine;
        _logger = logger;
    }

    public IReadOnlyList<DesktopReport> GetReports()
    {
        ImmutableArray<PowerBIDesktopInstance> instances;
        try
        {
            instances = PowerBIDesktopInstance.GetInstances();
        }
        catch (Win32Exception exception)
        {
            // The web UI polls every 10 s while the list is shown (PBIDesktop.CheckSeconds). A BravoException is a
            // 409 with a warning log record and no telemetry; the web UI shows the text of its code. An unhandled
            // Win32Exception would be a 500, an error log record and a telemetry exception at every poll.
            throw new BravoException(
                ErrorCode.DesktopReportsListFailed, "Windows did not list the processes or the TCP listeners.", exception);
        }

        // The engines are read at the same time: an engine that does not answer delays the list by one connect
        // time-out, however many instances are running.
        var reports = new DesktopReport[instances.Length];
        Parallel.For(0, instances.Length, index => reports[index] = FromInstance(instances[index]));

        return reports;
    }

    /// <summary>
    /// Returns the report of <paramref name="instance"/>, with the mode of the first item that the instance
    /// lacks, in the order in which a starting instance gets them: window title, engine, port, database.
    /// </summary>
    internal DesktopReport FromInstance(PowerBIDesktopInstance instance)
    {
        if (instance.ReportName is null)
        {
            return Unsupported(instance, DesktopReportConnectionMode.UnsupportedProcessNotReady);
        }

        if (instance.EngineProcessId is null)
        {
            return Unsupported(instance, DesktopReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound);
        }

        if (instance.Port is not { } port)
        {
            return Unsupported(instance, DesktopReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound);
        }

        var engine = ProbeEngine(port, instance.Address);
        if (engine.ConnectionMode != DesktopReportConnectionMode.Supported)
        {
            return Unsupported(instance, engine.ConnectionMode);
        }

        return new DesktopReport
        {
            ProcessId = instance.ProcessId,
            Name = instance.ReportName,
            ServerName = DesktopReportDataSource.ForEnginePort(port),
            DatabaseName = engine.DatabaseName,
            ConnectionMode = DesktopReportConnectionMode.Supported,
        };
    }

    private static DesktopReport Unsupported(PowerBIDesktopInstance instance, DesktopReportConnectionMode connectionMode)
    {
        return new DesktopReport { ProcessId = instance.ProcessId, Name = instance.ReportName, ConnectionMode = connectionMode };
    }

    private DesktopEngineState ProbeEngine(int port, IPAddress? address)
    {
        try
        {
            return _probeEngine(port, address);
        }
        catch (Exception exception)
        {
            // Any exception, because the Analysis Services client library does not document which ones a
            // connection throws, and the list is read again and again: every 10 s while the web UI shows it, and
            // every second while a file opens (DesktopReportOpening). An exception that left this method would fail
            // the whole list with a 500, an error log record and a telemetry exception at every read.
            // The failure of one engine is the connection mode of its report, and the other reports are listed.
            LogEngineNotRead(exception, port);

            return new DesktopEngineState(DesktopReportConnectionMode.UnsupportedConnectionException, null);
        }
    }
}
