using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Vpax;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.DataModel;

internal static class ModelEndpoints
{
    /// <summary>
    /// The largest VPAX file or dictionary that the API accepts, which File Explorer shows as 100 MB. The page checks
    /// this limit before it sends a file, because a browser can report a closed connection instead of the host's
    /// response.
    /// </summary>
    public const int MaxFileSize = 100 * 1024 * 1024;

    /// <summary>
    /// The largest request that the API accepts. It holds a VPAX file and its dictionary, and leaves room for what the
    /// form adds to them, such as their names, so that files within the limit are never refused.
    /// </summary>
    public const long MaxRequestSize = 2L * MaxFileSize + 64 * 1024;

    public static void MapModelEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/analysis-services/models/{modelId}/analyze", AnalyzeAnalysisServicesModelAsync);
        endpoints.MapPost("/power-bi/desktop/reports/{reportId}/analyze", AnalyzeDesktopReportAsync);
        endpoints.MapPost("/power-bi/service/semantic-models/{semanticModelId}/analyze", AnalyzeSemanticModelAsync);
        endpoints.MapPost("/vpax/analyze", AnalyzeVpax)
            // Antiforgery protects requests that a browser authenticates with its cookies. The API accepts only the key
            // in the Authorization header, which a page of another site can't send.
            .DisableAntiforgery()
            // ASP.NET Core writes files over 64 KB to a temporary file, but the page promises that the dictionary is
            // never stored.
            .WithFormOptions(memoryBufferThreshold: MaxFileSize, multipartBodyLengthLimit: MaxFileSize)
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestSize));
    }

    private static async Task<Results<Ok<AnalysisServicesModelContentInfo>, ProblemHttpResult>>
        AnalyzeAnalysisServicesModelAsync(
            string modelId,
            AnalysisServicesModelProvider modelProvider,
            CancellationToken cancellationToken)
    {
        var result = await modelProvider.GetContentAsync(modelId, cancellationToken);

        return result.ToHttpResult(content => new AnalysisServicesModelContentInfo(content));
    }

    private static async Task<Results<Ok<ModelInfo>, ProblemHttpResult>> AnalyzeDesktopReportAsync(
        string reportId,
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        var result = await reportProvider.GetModelAsync(reportId, cancellationToken);

        return result.ToHttpResult(model => new ModelInfo(model));
    }

    private static async Task<Results<Ok<ServiceSemanticModelContentInfo>, ProblemHttpResult>>
        AnalyzeSemanticModelAsync(
            string semanticModelId,
            ServiceSemanticModelProvider semanticModelProvider,
            CancellationToken cancellationToken)
    {
        var result = await semanticModelProvider.GetContentAsync(semanticModelId, cancellationToken);

        return result.ToHttpResult(content => new ServiceSemanticModelContentInfo(content));
    }

    private static Results<Ok<ModelInfo>, ProblemHttpResult> AnalyzeVpax(IFormFile file, IFormFile? dictionary)
    {
        using var stream = file.OpenReadStream();
        using var dictionaryStream = dictionary?.OpenReadStream();

        return VpaxFile.Read(stream, dictionaryStream).ToHttpResult(model => new ModelInfo(model));
    }
}
