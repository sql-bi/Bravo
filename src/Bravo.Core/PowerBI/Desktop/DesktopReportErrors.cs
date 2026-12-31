using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Bravo.Core.PowerBI.Desktop;

internal static class DesktopReportErrors
{
    /// <summary>
    /// Gets the error for a report whose model is on a server. Bravo can open that model only when the user starts it
    /// from the External Tools ribbon, because only then does Power BI Desktop say where the model is.
    /// </summary>
    public static Error LiveConnection { get; } =
        new("power-bi/desktop/live-connection", "The report has a live connection to its model.");

    /// <summary>
    /// Gets the error for a computer where Windows has no application for PBIX files.
    /// </summary>
    public static Error NotInstalled { get; } =
        new("power-bi/desktop/not-installed", "No app is set up to open PBIX files.");

    /// <summary>
    /// Gets the error for a report whose model isn't ready, because Power BI Desktop is still loading or replacing it.
    /// </summary>
    public static Error NotReady { get; } =
        new("power-bi/desktop/not-ready", "Power BI Desktop is still loading the report.");

    public static Error OpenTimedOut { get; } =
        new("power-bi/desktop/open-timed-out", "Power BI Desktop is taking too long to open the file.");

    public static Error ReportClosed { get; } =
        new("power-bi/desktop/report-closed", "The report was closed in Power BI Desktop.");

    public static Error ConnectionFailed(Exception exception)
    {
        return new("power-bi/desktop/connection-failed", "Bravo can't connect to the report's model.", exception);
    }

    public static Error NotResponding(Exception exception)
    {
        return new("power-bi/desktop/not-responding", "Power BI Desktop isn't responding.", exception);
    }

    public static Error OpenFailed(Win32Exception exception)
    {
        return new("power-bi/desktop/open-failed", "Windows can't open the file.", exception)
        {
            // .NET adds the paths of the file and of the working directory to the message.
            Detail = Marshal.GetPInvokeErrorMessage(exception.NativeErrorCode),
        };
    }

    public static Error PreviewFailed(Exception exception)
    {
        return new("power-bi/desktop/preview-failed", "Power BI Desktop can't calculate the preview.", exception);
    }

    public static Error ReadFailed(Exception exception)
    {
        return new("power-bi/desktop/read-failed", "Bravo can't read the report's model.", exception);
    }

    public static Error UpdateFailed(Exception exception)
    {
        return new("power-bi/desktop/update-failed", "Power BI Desktop didn't accept the changes.", exception);
    }
}
