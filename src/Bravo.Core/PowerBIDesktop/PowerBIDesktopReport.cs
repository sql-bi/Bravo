namespace Bravo.Core.PowerBIDesktop;

/// <summary>
/// Represents the report that a running instance of Power BI Desktop has open.
/// </summary>
public sealed record PowerBIDesktopReport
{
    /// <summary>
    /// Gets the ID of the Power BI Desktop process.
    /// </summary>
    public required int ProcessId { get; init; }

    /// <summary>
    /// Gets the name of the report, or <see langword="null"/> if Power BI Desktop has no main window with a title
    /// yet.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>
    /// Gets the server name of the report's Analysis Services instance, such as <c>localhost:51000</c>, or
    /// <see langword="null"/> if <see cref="ConnectionMode"/> isn't <see cref="DesktopReportConnectionMode.Supported"/>.
    /// </summary>
    public string? ServerName { get; init; }

    /// <summary>
    /// Gets the name of the database that holds the report's model, or <see langword="null"/> if
    /// <see cref="ConnectionMode"/> isn't <see cref="DesktopReportConnectionMode.Supported"/>.
    /// </summary>
    public string? DatabaseName { get; init; }

    /// <summary>
    /// Gets a value that indicates whether the application can connect to the report's model.
    /// </summary>
    public required DesktopReportConnectionMode ConnectionMode { get; init; }
}
