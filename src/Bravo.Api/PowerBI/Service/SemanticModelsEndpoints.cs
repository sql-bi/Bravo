using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.PowerBI.Service;

internal static class SemanticModelsEndpoints
{
    private const string Tag = "Power BI service";

    public static void MapSemanticModels(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/power-bi/service/semantic-models", ListSemanticModelsAsync)
            .WithName("ListSemanticModels")
            .WithTags(Tag)
            .WithSummary(
                "Lists the Power BI semantic models that the signed-in account can access, in no particular "
                + "order. Every request reads the list from the service. Errors: SignInRequired if no account "
                + "is signed in or its sign-in can't be refreshed without user interaction; ServiceRequestFailed "
                + "if the service returns an unexpected response; a network error code if a request doesn't "
                + "reach its server.")
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Ok<SemanticModelDetails[]>> ListSemanticModelsAsync(
        ServiceSessionStore sessions,
        SemanticModelCatalog catalog,
        CancellationToken cancellationToken)
    {
        var session = sessions.GetRequiredSession();
        var models = await catalog.ListAsync(session, cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(models.Select(SemanticModelDetails.FromModel).ToArray());
    }
}
