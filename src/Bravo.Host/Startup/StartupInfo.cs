using Bravo.Core.Startup;
using Bravo.Host.Diagnostics;
using Bravo.Host.PowerBI.Desktop;
using Bravo.Host.PowerBI.Service;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Startup;

internal sealed record StartupInfo(
    DesktopReportInfo? Report,
    string? SemanticModelId,
    ServiceSemanticModelNameInfo? SemanticModelName,
    ProblemDetails? Problem)
{
    public StartupInfo(StartupResult result)
        : this(
            result.Report is null ? null : new DesktopReportInfo(result.Report),
            result.SemanticModelId,
            result.SemanticModelName is null ? null : new ServiceSemanticModelNameInfo(result.SemanticModelName),
            result.Error?.ToProblemDetails())
    {
    }
}
