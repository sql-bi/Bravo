using System;
using Bravo.Api.Application;
using Bravo.Api.Browser;
using Bravo.Api.Events;
using Bravo.Api.Files;
using Bravo.Api.Logging;
using Bravo.Api.Network;
using Bravo.Api.Options;
using Bravo.Api.Policies;
using Bravo.Api.PowerBIDesktop;
using Bravo.Api.PowerBIService;
using Bravo.Api.Releases;
using Bravo.Api.Telemetry;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api;

public static class ApiApplicationExtensions
{
    /// <summary>
    /// Adds the API middleware to the request pipeline and maps the API routes.
    /// </summary>
    public static WebApplication UseApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // Register the exception handler and the status code pages first so that an exception or an empty error
        // response from any later middleware becomes a problem details response.
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        app.UseHostFiltering();
        app.UseRouting();

        // CORS must run before authentication. A browser sends preflight requests without the Authorization
        // header, so the fallback authorization policy would otherwise reject them with a 401.
        app.UseCors();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapRoutes();

        return app;
    }

    private static void MapRoutes(this IEndpointRouteBuilder app)
    {
        // Every route can return these two responses, so the group declares them once.
        var routes = app.MapGroup(string.Empty)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

        // The OpenAPI document lists the paths and the tags in the order in which the routes are mapped, so changing
        // this order moves them in the contract file, src/Bravo.Api/openapi.json.
        routes.MapApplication();
        routes.MapOptions();
        routes.MapPolicies();
        routes.MapEvents();
        routes.MapLog();
        routes.MapNetwork();
        routes.MapReleases();
        routes.MapBrowser();
        routes.MapFiles();
        routes.MapTelemetry();
        routes.MapPowerBIDesktop();
        routes.MapPowerBIService();
    }
}
