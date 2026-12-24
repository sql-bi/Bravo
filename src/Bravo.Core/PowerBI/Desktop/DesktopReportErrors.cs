using System;

namespace Bravo.Core.PowerBI.Desktop;

internal static class DesktopReportErrors
{
    /// <summary>
    /// The model is in the Power BI service or on a server, not in Power BI Desktop.
    /// </summary>
    public static Error LiveConnection { get; } =
        new("power-bi/desktop/live-connection", "The report has a live connection to its model.");

    public static Error ConnectionFailed(Exception exception)
    {
        return new("power-bi/desktop/connection-failed", "Bravo can't connect to the report's model.", exception);
    }
}
