using Bravo.Core.PowerBI.Tabular;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// The model of a report that is open in Power BI Desktop, named by the server and the database of its Analysis
/// Services engine.
/// </summary>
/// <remarks>
/// The two names are those of a <see cref="DesktopReport"/>, or the ones that Power BI Desktop passed when it
/// started the application as an external tool. For a report with a live connection, Power BI Desktop passes
/// the remote server that the report is connected to.
/// </remarks>
public sealed record DesktopReportTarget : TabularSessionTarget
{
    /// <summary>
    /// The server name, such as <c>localhost:51000</c>.
    /// </summary>
    public required string ServerName { get; init; }

    public required string DatabaseName { get; init; }
}
