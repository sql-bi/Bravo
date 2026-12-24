using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Host.Diagnostics;
using Bravo.Host.PowerBI.Desktop;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Startup;

/// <summary>
/// The report that the web UI opens at startup and the problem that it displays, if any. Both are present if the
/// arguments identify a report but also contain a mistake.
/// </summary>
internal sealed record StartupInfo(DesktopReportInfo? Report, ProblemDetails? Problem)
{
    public StartupInfo(DesktopReport? report, Error? error)
        : this(report is null ? null : new DesktopReportInfo(report), error?.ToProblemDetails())
    {
    }
}
