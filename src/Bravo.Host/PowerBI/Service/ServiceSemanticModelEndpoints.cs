using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices.Servers;
using Bravo.Core.PowerBI.Service;
using Bravo.Host.AnalysisServices;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.PowerBI.Service;

internal static class ServiceSemanticModelEndpoints
{
    public static void MapServiceSemanticModelEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/power-bi/service/semantic-models", GetSemanticModelsAsync);
        endpoints.MapPost("/power-bi/service/semantic-models/find", FindSemanticModelAsync);
        endpoints.MapPost(
            "/power-bi/service/semantic-models/{semanticModelId}/find-server-model",
            FindServerModelAsync);
    }

    private static async Task<Results<Ok<ServiceSemanticModelInfo>, ProblemHttpResult>> FindSemanticModelAsync(
        ServiceSemanticModelNameInfo name,
        ServiceSemanticModelProvider semanticModelProvider,
        CancellationToken cancellationToken)
    {
        var result = await semanticModelProvider.FindSemanticModelAsync(
            name.ToServiceSemanticModelName(),
            cancellationToken);

        return result.ToHttpResult(model => new ServiceSemanticModelInfo(model));
    }

    private static async Task<Results<Ok<AnalysisServicesModelInfo>, ProblemHttpResult>> FindServerModelAsync(
        string semanticModelId,
        ServiceSemanticModelProvider semanticModelProvider,
        AnalysisServicesModelProvider serverModelProvider,
        CancellationToken cancellationToken)
    {
        var result = await semanticModelProvider.FindServerModelAsync(semanticModelId, cancellationToken);
        if (result.IsSuccess)
        {
            // From now on, Bravo works with the server and no longer needs the Power BI account.
            serverModelProvider.Add(result.Value);
        }

        return result.ToHttpResult(model => new AnalysisServicesModelInfo(model));
    }

    private static async Task<Results<Ok<ServiceSemanticModelInfo[]>, ProblemHttpResult>> GetSemanticModelsAsync(
        ServiceSemanticModelProvider semanticModelProvider,
        CancellationToken cancellationToken)
    {
        var result = await semanticModelProvider.GetSemanticModelsAsync(cancellationToken);

        return result.ToHttpResult(
            models => models.Select(model => new ServiceSemanticModelInfo(model)).ToArray());
    }
}
