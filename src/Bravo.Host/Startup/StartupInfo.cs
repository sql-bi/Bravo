using Bravo.Core.Startup;
using Bravo.Host.AnalysisServices;
using Bravo.Host.Diagnostics;
using Bravo.Host.PowerBI.Desktop;
using Bravo.Host.PowerBI.Service;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Startup;

internal sealed record StartupInfo(
    DesktopReportInfo? Report,
    string? SemanticModelId,
    ServiceSemanticModelNameInfo? SemanticModelName,
    AnalysisServicesModelInfo? ServerModel,
    ProblemDetails? Problem)
{
    public StartupInfo(StartupResult result)
        : this(
            result.Report is null ? null : new DesktopReportInfo(result.Report),
            result.SemanticModelId,
            result.SemanticModelName is null ? null : new ServiceSemanticModelNameInfo(result.SemanticModelName),
            result.ServerModel is null ? null : new AnalysisServicesModelInfo(result.ServerModel),
            result.Error?.ToProblemDetails())
    {
    }
}
