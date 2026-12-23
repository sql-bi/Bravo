using Bravo.Core.PowerBI.Desktop;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.PowerBI.Desktop;

/// <summary>
/// A report that is open in Power BI Desktop, with its database or the problem that keeps Bravo from using it.
/// </summary>
internal sealed record DesktopReportInfo(
    string ReportName,
    string ServerName,
    string? DatabaseName,
    ProblemDetails? Problem)
{
    public DesktopReportInfo(DesktopReport report)
        : this(
            report.Name,
            report.Server,
            report.Database.IsSuccess ? report.Database.Value : null,
            report.Database.IsSuccess ? null : DesktopReportProblem.Create(report.Database.Error))
    {
    }
}
