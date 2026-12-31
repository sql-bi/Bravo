using System;
using System.ComponentModel;
using System.Diagnostics;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.AnalysisServices;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

/// <summary>
/// Provides information about a process that Power BI Desktop started as an external tool.
/// </summary>
internal static class DesktopExternalTool
{
    /// <summary>
    /// Returns the name of the report that was open when the user clicked the tool on the External Tools ribbon, or
    /// <see langword="null"/> if Power BI Desktop didn't start the process. For a report with a live connection, this
    /// is the only way to get the name, because the command-line arguments refer to the server.
    /// </summary>
    public static string? GetReportName(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            if (process.GetParentId() is not { } parentId)
            {
                return null;
            }

            using var parent = Process.GetProcessById(parentId);

            return GetReportName(parent.ProcessName, parent.MainWindowTitle);
        }
        // One of the processes has exited, or Windows can't list them.
        catch (Exception exception)
            when (exception is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null;
        }
    }

    internal static string? GetReportName(string parentName, string parentWindowTitle)
    {
        if (parentName != "PBIDesktop")
        {
            return null;
        }

        var name = DesktopWindowTitle.Parse(parentWindowTitle).NameWithoutMarker;

        return name.Length > 0 ? name : null;
    }
}
