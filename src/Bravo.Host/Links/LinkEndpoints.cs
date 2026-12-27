using Bravo.Core.Links;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Links;

internal static class LinkEndpoints
{
    public static void MapLinkEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/links/open", OpenLink);
    }

    /// <summary>
    /// Opens an address in the user's browser.
    /// </summary>
    private static Results<NoContent, ProblemHttpResult> OpenLink(
        OpenLinkRequest request,
        // Without this attribute, a host whose program adds no launcher, as in some tests, doesn't start.
        [FromServices] IBrowserLauncher browserLauncher)
    {
        return browserLauncher.Launch(request.Address).ToHttpResult();
    }
}
