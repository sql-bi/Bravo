using Bravo.Core.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.Application;

internal static class ApplicationEndpoints
{
    public static void MapApplication(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/application", GetApplication)
            .WithName(nameof(GetApplication))
            .WithTags("Application")
            .WithSummary("Gets the application version, the user's culture, and the type of build.");
    }

    private static Ok<ApplicationDetails> GetApplication(BravoHostEnvironment environment)
    {
        return TypedResults.Ok(ApplicationDetails.FromEnvironment(environment));
    }
}
