using System;

namespace Bravo.Core.PowerBI.Desktop;

internal static class DesktopReportErrors
{
    /// <summary>
    /// The model is in the Power BI service or on a server, not in Power BI Desktop.
    /// </summary>
    public static Error LiveConnection { get; } =
        new("power-bi/desktop/live-connection", "The report has a live connection to its model.");

    /// <summary>
    /// Power BI Desktop is still loading the report, or is replacing its model.
    /// </summary>
    public static Error NotReady { get; } =
        new("power-bi/desktop/not-ready", "Power BI Desktop is still loading the report.");

    public static Error ReportClosed { get; } =
        new("power-bi/desktop/report-closed", "The report was closed in Power BI Desktop.");

    public static Error ConnectionFailed(Exception exception)
    {
        return new("power-bi/desktop/connection-failed", "Bravo can't connect to the report's model.", exception);
    }

    /// <summary>
    /// The engine took too long to answer. It may be busy, for example with a refresh.
    /// </summary>
    public static Error NotResponding(Exception exception)
    {
        return new("power-bi/desktop/not-responding", "Power BI Desktop isn't responding.", exception);
    }

    public static Error ReadFailed(Exception exception)
    {
        return new("power-bi/desktop/read-failed", "Bravo can't read the report's model.", exception);
    }
}
