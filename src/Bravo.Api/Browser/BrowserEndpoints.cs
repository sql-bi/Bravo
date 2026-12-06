using Bravo.Core.Browser;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.Browser;

internal static class BrowserEndpoints
{
    public static void MapBrowser(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/browser/open", OpenInBrowser)
            .WithName(nameof(OpenInBrowser))
            .WithTags("Browser")
            .WithSummary("Opens a web page in the user's default browser. Only a page on one of the application's trusted sites can be opened.")
            .ProducesValidationProblem();
    }

    private static NoContent OpenInBrowser(OpenInBrowserRequest request, IBrowserLauncher browserLauncher)
    {
        browserLauncher.Open(request.Address);

        return TypedResults.NoContent();
    }
}
