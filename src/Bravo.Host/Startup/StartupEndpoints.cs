using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Startup;
using Bravo.Host.Diagnostics;
using Bravo.Host.PowerBI.Desktop;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Startup;

internal static class StartupEndpoints
{
    /// <summary>
    /// Maps the endpoint that the web UI calls at startup. The program that runs the host must add its
    /// <see cref="StartupArguments"/> to the services.
    /// </summary>
    public static void MapStartupEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/startup", GetStartupAsync);
    }

    private static async Task<Ok<StartupInfo>> GetStartupAsync(
        [FromServices] StartupArguments arguments,
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        if (arguments.Server is null || arguments.Database is null)
        {
            return TypedResults.Ok(new StartupInfo(Report: null, arguments.Error?.ToProblemDetails()));
        }

        // The server is enough to identify the report, because each Power BI Desktop engine hosts a single model.
        var result = await reportProvider.FindReportAsync(arguments.Server, cancellationToken);
        var report = result.IsSuccess ? new DesktopReportInfo(result.Value) : null;
        var error = result.Error ?? arguments.Error;

        return TypedResults.Ok(new StartupInfo(report, error?.ToProblemDetails()));
    }
}
