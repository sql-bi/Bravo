using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Host.PowerBI.Desktop;

/// <summary>
/// Represents a report that is open in Power BI Desktop. It doesn't say whether Bravo can use the report's model,
/// because Bravo finds that out only when it reads the model.
/// </summary>
internal sealed record DesktopReportInfo(string Id, string Name, bool IsLoading)
{
    public DesktopReportInfo(DesktopReport report)
        : this(report.Id, report.Name, report.IsLoading)
    {
    }
}
