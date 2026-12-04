using System;
using Bravo.Api.Application;
using Bravo.Api.Browser;
using Bravo.Api.Diagnostics;
using Bravo.Api.Events;
using Bravo.Api.Files;
using Bravo.Api.Network;
using Bravo.Api.Options;
using Bravo.Api.Policies;
using Bravo.Api.PowerBI.Desktop;
using Bravo.Api.PowerBI.Service;
using Bravo.Api.Releases;
using Bravo.Api.Telemetry;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api;

public static class ApiApplicationExtensions
{
    /// <summary>
    /// Adds the middleware pipeline and the routes of the API.
    /// </summary>
    public static WebApplication UseApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // First in the pipeline, so that an exception or an error response without a body from any later
        // middleware becomes a problem details response.
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        app.UseHostFiltering();
        app.UseRouting();

        // CORS runs before authentication and authorization. A browser sends a CORS preflight request without the
        // Authorization header, so the fallback authorization policy would reject it with status 401.
        app.UseCors();
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapRoutes();

        return app;
    }

    private static void MapRoutes(this IEndpointRouteBuilder app)
    {
        // Every route is mapped in this group, which adds to the OpenAPI document the two responses that any route
        // can return: status 401 and status 500.
        var routes = app.MapGroup(string.Empty)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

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
        routes.MapDesktopReports();
        routes.MapServiceAccount();
        routes.MapSemanticModels();
    }
}
