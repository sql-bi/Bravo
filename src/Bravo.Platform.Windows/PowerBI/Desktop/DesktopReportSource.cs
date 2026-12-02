using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBIDesktop;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

/// <summary>
/// Lists the reports of the running instances of Power BI Desktop.
/// </summary>
/// <remarks>
/// Every call reads the processes and the TCP listeners of the computer again: nothing is kept between two calls.
/// </remarks>
public sealed class DesktopReportSource : IDesktopReportSource
{
    public IReadOnlyList<DesktopReport> GetReports()
    {
        try
        {
            return [.. PowerBIDesktopInstance.GetInstances().Select(FromInstance)];
        }
        catch (Win32Exception exception)
        {
            // The web UI polls every 10 s while the list is shown (PBIDesktop.CheckSeconds). A BravoException is a
            // 409 with a warning log record and no telemetry; the web UI shows the text of its code. An unhandled
            // Win32Exception would be a 500, an error log record and a telemetry exception at every poll.
            throw new BravoException(
                ErrorCode.DesktopReportsListFailed, "Windows did not list the processes or the TCP listeners.", exception);
        }
    }

    internal static DesktopReport FromInstance(PowerBIDesktopInstance instance)
    {
        var connectionMode = GetConnectionMode(instance);
        var isSupported = connectionMode == DesktopReportConnectionMode.Supported;

        return new DesktopReport
        {
            ProcessId = instance.ProcessId,
            Name = instance.ReportName,
            ServerName = isSupported ? GetServerName(instance.Port!.Value) : null,
            ConnectionMode = connectionMode,
        };
    }

    /// <summary>
    /// Returns the mode of the first item that the instance lacks, in the order in which a starting instance gets
    /// them: window title, engine, port.
    /// </summary>
    private static DesktopReportConnectionMode GetConnectionMode(PowerBIDesktopInstance instance)
    {
        if (instance.ReportName is null)
        {
            return DesktopReportConnectionMode.UnsupportedProcessNotReady;
        }

        if (instance.EngineProcessId is null)
        {
            return DesktopReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound;
        }

        if (instance.Port is null)
        {
            return DesktopReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound;
        }

        return DesktopReportConnectionMode.Supported;
    }

    private static string GetServerName(int port)
    {
        // "localhost" resolves to 127.0.0.1 and ::1, on which the engine listens. Power BI Desktop passes the same
        // form to an external tool.
        return string.Create(CultureInfo.InvariantCulture, $"localhost:{port}");
    }
}
