using Bravo.Core.Startup;
using Bravo.Host.Diagnostics;
using Bravo.Host.PowerBI.Desktop;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Startup;

internal sealed record StartupInfo(DesktopReportInfo? Report, ProblemDetails? Problem)
{
    public StartupInfo(StartupResult result)
        : this(
            result.Report is null ? null : new DesktopReportInfo(result.Report),
            result.Error?.ToProblemDetails())
    {
    }
}
