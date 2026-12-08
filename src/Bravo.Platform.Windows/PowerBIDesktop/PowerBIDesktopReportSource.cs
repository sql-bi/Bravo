using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Hosting;
using Bravo.Core.PowerBIDesktop;
using Microsoft.AnalysisServices.Tabular;
using Microsoft.Extensions.Logging;
using CompatibilityMode = Microsoft.AnalysisServices.CompatibilityMode;

namespace Bravo.Platform.Windows.PowerBIDesktop;

/// <summary>
/// Provides the reports of the running instances of Power BI Desktop. For each instance, it connects to its Analysis
/// Services instance to read the compatibility mode and the databases.
/// </summary>
public sealed partial class PowerBIDesktopReportSource : IPowerBIDesktopReportSource
{
    // An Analysis Services instance on the loopback address responds within milliseconds, and one that doesn't
    // respond delays the whole list by this time.
    private const int ConnectTimeoutSeconds = 1;

    private readonly ILogger<PowerBIDesktopReportSource> _logger;
    private readonly Func<IReadOnlyList<PowerBIDesktopInstance>> _getInstances;
    private readonly Func<string, (CompatibilityMode CompatibilityMode, IReadOnlyList<string> DatabaseNames)> _readServer;

    private readonly Lock _failedProcessIdsLock = new();

    // The Power BI Desktop processes whose Analysis Services instance couldn't be connected to at the last read.
    private HashSet<int> _failedProcessIds = [];

    public PowerBIDesktopReportSource(ILogger<PowerBIDesktopReportSource> logger)
        : this(logger, PowerBIDesktopInstance.GetInstances, ReadServer)
    {
    }

    // Tests pass functions that stand in for the discovery and for the connection to an Analysis Services instance.
    internal PowerBIDesktopReportSource(
        ILogger<PowerBIDesktopReportSource> logger,
        Func<IReadOnlyList<PowerBIDesktopInstance>> getInstances,
        Func<string, (CompatibilityMode CompatibilityMode, IReadOnlyList<string> DatabaseNames)> readServer)
    {
        _logger = logger;
        _getInstances = getInstances;
        _readServer = readServer;
    }

    public IReadOnlyList<PowerBIDesktopReport> GetReports()
    {
        IReadOnlyList<PowerBIDesktopInstance> instances;
        try
        {
            instances = _getInstances();
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException { InnerException: Win32Exception })
        {
            // The web UI reads the list every 10 seconds while it shows it. A BravoException is a 409 response with a
            // warning and no telemetry. Any other exception would be a 500 response, an error, and a telemetry item
            // at every read.
            throw new BravoException(ErrorCode.DesktopReportsListFailed, "Windows couldn't list the processes or the TCP listeners.", exception);
        }

        // Connect to the Analysis Services instances in parallel, so that one that doesn't respond delays the list by
        // one connect timeout, however many instances are running.
        var reports = new PowerBIDesktopReport[instances.Count];
        var connectionFailures = new Exception?[instances.Count];
        Parallel.For(0, instances.Count, index => reports[index] = CreateReport(instances[index], out connectionFailures[index]));

        LogNewConnectionFailures(instances, connectionFailures);

        return reports;
    }

    /// <summary>
    /// Connects to the Analysis Services instance at the specified data source, and reads its compatibility mode
    /// and the names of its databases.
    /// </summary>
    /// <remarks>
    /// If the connection fails, the exception from the Analysis Services client library isn't caught.
    /// </remarks>
    internal static (CompatibilityMode CompatibilityMode, IReadOnlyList<string> DatabaseNames) ReadServer(string dataSource)
    {
        // The data source is made of an IP address or localhost and a port, so it needs no quoting. Without a connect
        // timeout, the client library waits without limit for an instance that accepts the connection and then
        // doesn't respond. The application name identifies the connection in a trace.
        var connectionString = string.Create(
            CultureInfo.InvariantCulture,
            $"Data Source={dataSource};Integrated Security=SSPI;Connect Timeout={ConnectTimeoutSeconds};Application Name={BravoHostEnvironment.ApplicationName}");

        using var server = new Server();
        server.Connect(connectionString);

        var databaseNames = new List<string>();
        foreach (Database database in server.Databases)
        {
            databaseNames.Add(database.Name);
        }

        return (server.CompatibilityMode, databaseNames);
    }

    private PowerBIDesktopReport CreateReport(PowerBIDesktopInstance instance, out Exception? connectionFailure)
    {
        connectionFailure = null;

        // Check the parts in the order in which a starting instance gets them, which is the window title, then the
        // Analysis Services instance, its listener, and the model's database.
        if (instance.ReportName is null)
        {
            return CreateReport(instance, DesktopReportConnectionMode.UnsupportedProcessNotReady);
        }

        if (instance.AnalysisServicesProcessId is null)
        {
            return CreateReport(instance, DesktopReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound);
        }

        if (instance.AnalysisServicesEndPoint is not { } endPoint)
        {
            return CreateReport(instance, DesktopReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound);
        }

        var serverName = string.Create(CultureInfo.InvariantCulture, $"localhost:{endPoint.Port}");

        // Connect to an IPv4 address directly. The name localhost resolves to ::1 first, and if the instance doesn't
        // listen on ::1, Windows takes about two seconds to refuse the connection, which exceeds the connect timeout.
        var dataSource = endPoint.AddressFamily == AddressFamily.InterNetwork ? endPoint.ToString() : serverName;

        (CompatibilityMode CompatibilityMode, IReadOnlyList<string> DatabaseNames) server;
        try
        {
            server = _readServer(dataSource);
        }
        catch (Exception exception)
        {
            // The client library doesn't document which exceptions a connection throws. A failed connection becomes
            // the connection mode of that report, and the other reports are still listed.
            connectionFailure = exception;

            return CreateReport(instance, DesktopReportConnectionMode.UnsupportedConnectionException);
        }

        if (server.CompatibilityMode != CompatibilityMode.PowerBI)
        {
            return CreateReport(instance, DesktopReportConnectionMode.UnsupportedAnalysisServicesCompatibilityMode);
        }

        // Power BI Desktop holds a report's model in one database. The application identifies a model by its
        // database, so it doesn't choose among several.
        return server.DatabaseNames.Count switch
        {
            0 => CreateReport(instance, DesktopReportConnectionMode.UnsupportedDatabaseCollectionEmpty),
            1 => CreateReport(instance, DesktopReportConnectionMode.Supported) with
            {
                ServerName = serverName,
                DatabaseName = server.DatabaseNames[0],
            },
            _ => CreateReport(instance, DesktopReportConnectionMode.UnsupportedDatabaseCollectionUnexpectedCount),
        };
    }

    private static PowerBIDesktopReport CreateReport(PowerBIDesktopInstance instance, DesktopReportConnectionMode connectionMode)
    {
        return new PowerBIDesktopReport { ProcessId = instance.ProcessId, Name = instance.ReportName, ConnectionMode = connectionMode };
    }

    private void LogNewConnectionFailures(IReadOnlyList<PowerBIDesktopInstance> instances, Exception?[] connectionFailures)
    {
        // Log a failed connection only when it starts, because an instance that loads a large model doesn't respond
        // for minutes, and the list is read every second while a file opens. The lock keeps two concurrent reads
        // from logging the same failure.
        lock (_failedProcessIdsLock)
        {
            var failedProcessIds = new HashSet<int>();
            for (var index = 0; index < instances.Count; index++)
            {
                if (connectionFailures[index] is not { } exception)
                {
                    continue;
                }

                var instance = instances[index];
                failedProcessIds.Add(instance.ProcessId);
                if (!_failedProcessIds.Contains(instance.ProcessId))
                {
                    Log.ConnectionFailed(_logger, exception, instance.ProcessId, instance.AnalysisServicesEndPoint!.Port);
                }
            }

            _failedProcessIds = failedProcessIds;
        }
    }

    private static partial class Log
    {
        // Logged as Information, not Warning, because a warning also goes to the Windows Event Log, and an instance
        // that is still loading a model doesn't respond either.
        [LoggerMessage(
            EventId = 1,
            Level = LogLevel.Information,
            Message = "Failed to connect to the Analysis Services instance of Power BI Desktop process {ProcessId} on port {Port}. The report is listed as UnsupportedConnectionException.")]
        public static partial void ConnectionFailed(ILogger logger, Exception exception, int processId, int port);
    }
}
