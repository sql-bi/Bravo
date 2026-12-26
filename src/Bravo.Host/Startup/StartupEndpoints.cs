using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Startup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;

namespace Bravo.Host.Startup;

internal static class StartupEndpoints
{
    public static void MapStartupEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/startup/wait", WaitForStartupAsync);
    }

    /// <summary>
    /// Waits for the next start of Bravo and returns what the page should show. Each start is returned only once, so
    /// reloading the page doesn't open the same report again.
    /// </summary>
    private static async Task<Results<Ok<StartupInfo>, NoContent>> WaitForStartupAsync(
        StartupReportProvider reportProvider,
        IHostApplicationLifetime lifetime,
        CancellationToken cancellationToken)
    {
        // The host waits for pending requests before it stops, and this one can stay pending forever.
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            lifetime.ApplicationStopping);
        try
        {
            var result = await reportProvider.GetNextAsync(cancellation.Token);

            return TypedResults.Ok(new StartupInfo(result));
        }
        catch (OperationCanceledException)
        {
            return TypedResults.NoContent();
        }
    }
}
