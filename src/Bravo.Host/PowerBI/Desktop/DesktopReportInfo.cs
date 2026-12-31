using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Host.PowerBI.Desktop;

/// <summary>
/// Represents a report that is open in Power BI Desktop. Even if it has no live connection, Bravo may not be able to use
/// its model, and finds that out only when it reads the model.
/// </summary>
internal sealed record DesktopReportInfo(string Id, string Name, bool IsLoading, bool HasLiveConnection)
{
    public DesktopReportInfo(DesktopReport report)
        : this(report.Id, report.Name, report.IsLoading, report.HasLiveConnection)
    {
    }
}
