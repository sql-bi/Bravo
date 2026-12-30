using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;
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
