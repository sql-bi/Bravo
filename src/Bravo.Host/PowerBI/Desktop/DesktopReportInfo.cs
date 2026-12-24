using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Host.PowerBI.Desktop;

/// <summary>
/// A report that is open in Power BI Desktop. Bravo finds out whether it can use the report's model only when an
/// operation reads it.
/// </summary>
internal sealed record DesktopReportInfo(string Id, string Name, bool IsLoading)
{
    public DesktopReportInfo(DesktopReport report)
        : this(report.Id, report.Name, report.IsLoading)
    {
    }
}
