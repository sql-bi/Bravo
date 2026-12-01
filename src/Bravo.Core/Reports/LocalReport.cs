namespace Bravo.Core.Reports;

/// <summary>
/// A report that is open in an instance of Power BI Desktop on this computer.
/// </summary>
public sealed record LocalReport
{
    /// <summary>
    /// The ID of the Power BI Desktop process.
    /// </summary>
    public required int ProcessId { get; init; }

    /// <summary>
    /// The name of the report, or <see langword="null"/> while Power BI Desktop has no main window with a title.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// The server name of the local Analysis Services engine of the report, such as <c>localhost:51000</c>.
    /// <see langword="null"/> unless <see cref="ConnectionMode"/> is
    /// <see cref="LocalReportConnectionMode.Supported"/>.
    /// </summary>
    public string? ServerName { get; init; }

    public required LocalReportConnectionMode ConnectionMode { get; init; }
}
