using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Api.PowerBI.Desktop;

/// <summary>
/// A report that is open in an instance of Power BI Desktop on this computer.
/// </summary>
public sealed record DesktopReportDetails
{
    /// <summary>
    /// The ID of the Power BI Desktop process. It identifies the report among the ones of a list.
    /// </summary>
    public required int Id { get; init; }

    /// <summary>
    /// The name of the report: the name of its file without the extension, or the name that Power BI Desktop
    /// gives a report that was never saved. Absent when <c>connectionMode</c> is
    /// <c>UnsupportedProcessNotReady</c>.
    /// </summary>
    public string? ReportName { get; init; }

    /// <summary>
    /// The server name of the local Analysis Services engine that holds the model of the report, such as
    /// <c>localhost:51000</c>. Present only when <c>connectionMode</c> is <c>Supported</c>.
    /// </summary>
    public string? ServerName { get; init; }

    /// <summary>
    /// The name of the database that holds the model of the report in that engine. The server name and the
    /// database name together identify the model. Present only when <c>connectionMode</c> is <c>Supported</c>.
    /// </summary>
    public string? DatabaseName { get; init; }

    /// <summary>
    /// Whether the application can connect to the model of the report, and why not.
    /// </summary>
    public required DesktopReportConnectionMode ConnectionMode { get; init; }

    internal static DesktopReportDetails FromReport(DesktopReport report)
    {
        return new DesktopReportDetails
        {
            Id = report.ProcessId,
            ReportName = report.Name,
            ServerName = report.ServerName,
            DatabaseName = report.DatabaseName,
            ConnectionMode = report.ConnectionMode,
        };
    }
}
