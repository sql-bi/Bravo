namespace Bravo.Api.PowerBI.Desktop;

/// <summary>
/// What became of a Power BI Desktop file that the host opened.
/// </summary>
public sealed record OpenedDesktopReport
{
    /// <summary>
    /// The report of the file, as the list of the reports gives it, once Power BI Desktop has loaded the file.
    /// Absent when Power BI Desktop closed before it showed the report, as when the user closed it while it loaded
    /// the file.
    /// </summary>
    public DesktopReportDetails? Report { get; init; }
}
