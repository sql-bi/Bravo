using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Features.AnalyzeModel;
using Bravo.Core.Features.AnalyzeModel.DataModel;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Features.AnalyzeModel;

internal static class AnalyzeModelEndpoints
{
    /// <summary>
    /// The largest VPAX file the API reads, which File Explorer shows as 100 MB. The page checks this size before it
    /// sends a file, because a browser can report a closed connection instead of the 413 that the host answers for a
    /// request over its limit.
    /// </summary>
    public const long MaxVpaxFileSize = 100 * 1024 * 1024;

    /// <summary>
    /// The largest request the API reads. It leaves room for what the form adds around the file, such as its boundaries
    /// and the file's name, so that a file the page lets through never makes the request too large.
    /// </summary>
    public const long MaxRequestSize = MaxVpaxFileSize + 64 * 1024;

    public static void MapAnalyzeModelEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/power-bi/desktop/reports/{reportId}/analyze", AnalyzeDesktopReportAsync);
        endpoints.MapPost("/vpax/analyze", AnalyzeVpax)
            // Antiforgery protects requests that a browser authenticates with its cookies. The API accepts only the key
            // in the Authorization header, which a page of another site can't send.
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestSize));
    }

    private static async Task<Results<Ok<ModelInfo>, ProblemHttpResult>> AnalyzeDesktopReportAsync(
        string reportId,
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        var result = await reportProvider.GetDaxModelAsync(reportId, cancellationToken);

        return result.ToHttpResult(daxModel => new ModelInfo(new Model(daxModel)));
    }

    private static Results<Ok<ModelInfo>, ProblemHttpResult> AnalyzeVpax(IFormFile file)
    {
        using var stream = file.OpenReadStream();

        return VpaxFile.Read(stream).ToHttpResult(model => new ModelInfo(model));
    }
}
