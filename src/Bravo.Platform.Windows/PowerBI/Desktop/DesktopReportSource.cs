using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBIDesktop;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

/// <summary>
/// Lists the reports of the running instances of Power BI Desktop. Every call reads the processes and the TCP
/// listeners of the computer again: nothing is kept between two calls.
/// </summary>
public sealed class DesktopReportSource : IDesktopReportSource
{
    // The web UI asks again every few seconds while it shows the list. A BravoException is a warning in the log,
    // and the web UI shows the text of its code in place of the list. Any other exception is an error, and is
    // sent to the telemetry at every request.
    public IReadOnlyList<DesktopReport> GetReports()
    {
        try
        {
            return [.. PowerBIDesktopInstance.GetInstances().Select(FromInstance)];
        }
        catch (Win32Exception exception)
        {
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

    // The first thing that is missing, in the order in which an instance gets them while it starts: the title of
    // its window, its engine, the port of its engine.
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

    // The engine listens on the IPv4 and on the IPv6 loopback address, and "localhost" names both. It is also
    // the server name that Power BI Desktop passes to an external tool, in the same form.
    private static string GetServerName(int port)
    {
        return string.Create(CultureInfo.InvariantCulture, $"localhost:{port}");
    }
}
