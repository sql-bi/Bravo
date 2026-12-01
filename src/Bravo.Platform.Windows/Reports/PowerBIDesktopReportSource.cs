using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Bravo.Core.Reports;
using Bravo.Platform.Windows.PowerBIDesktop;

namespace Bravo.Platform.Windows.Reports;

/// <summary>
/// Lists the reports of the running instances of Power BI Desktop. Every call reads the processes and the TCP
/// listeners of the computer again: nothing is kept between two calls.
/// </summary>
public sealed class PowerBIDesktopReportSource : ILocalReportSource
{
    public IReadOnlyList<LocalReport> GetReports()
    {
        return [.. PowerBIDesktopInstance.GetInstances().Select(FromInstance)];
    }

    internal static LocalReport FromInstance(PowerBIDesktopInstance instance)
    {
        var connectionMode = GetConnectionMode(instance);
        var isSupported = connectionMode == LocalReportConnectionMode.Supported;

        return new LocalReport
        {
            ProcessId = instance.ProcessId,
            Name = instance.ReportName,
            ServerName = isSupported ? GetServerName(instance.Port!.Value) : null,
            ConnectionMode = connectionMode,
        };
    }

    // The first thing that is missing, in the order in which an instance gets them while it starts: the title of
    // its window, its engine, the port of its engine.
    private static LocalReportConnectionMode GetConnectionMode(PowerBIDesktopInstance instance)
    {
        if (instance.ReportName is null)
        {
            return LocalReportConnectionMode.UnsupportedProcessNotReady;
        }

        if (instance.EngineProcessId is null)
        {
            return LocalReportConnectionMode.UnsupportedAnalysisServicesProcessNotFound;
        }

        if (instance.Port is null)
        {
            return LocalReportConnectionMode.UnsupportedAnalysisServicesConnectionNotFound;
        }

        return LocalReportConnectionMode.Supported;
    }

    // The engine listens on the IPv4 and on the IPv6 loopback address, and "localhost" names both. It is also
    // the server name that Power BI Desktop passes to an external tool, in the same form.
    private static string GetServerName(int port)
    {
        return string.Create(CultureInfo.InvariantCulture, $"localhost:{port}");
    }
}
