namespace Bravo.Api.PowerBIDesktop;

/// <summary>
/// The result of opening a Power BI Desktop file.
/// </summary>
public sealed record OpenedDesktopReport
{
    /// <summary>
    /// The report of the file, as the list of reports returns it, after Power BI Desktop has loaded the file. It's
    /// omitted if Power BI Desktop closed before it showed the report, for example because the user closed it while
    /// it loaded the file.
    /// </summary>
    public DesktopReportDetails? Report { get; init; }
}
