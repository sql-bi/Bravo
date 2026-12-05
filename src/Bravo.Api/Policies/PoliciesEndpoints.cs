using Bravo.Core.Policies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.Policies;

internal static class PoliciesEndpoints
{
    public static void MapPolicies(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/policies", GetPolicies)
            .WithName(nameof(GetPolicies))
            .WithTags("Policies")
            .WithSummary("Gets the policies that an administrator configured for the application. A configured policy takes precedence over the user option with the same name, and the option keeps the user's choice. The policies don't change while the application is running.");
    }

    private static Ok<PolicyDetails> GetPolicies(ApplicationPolicies policies)
    {
        return TypedResults.Ok(PolicyDetails.FromPolicies(policies));
    }
}
