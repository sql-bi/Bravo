namespace Bravo.Core.PowerBI.Desktop;

internal enum DesktopReportError
{
    /// <summary>
    /// The model is in the Power BI service or on a server, not in Power BI Desktop.
    /// </summary>
    LiveConnection,

    ConnectionFailed,
}
