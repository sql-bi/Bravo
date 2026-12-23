using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.PowerBI.Desktop;

internal static class DesktopReportEndpoints
{
    public static IEndpointConventionBuilder MapDesktopReportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapGet("/power-bi/desktop/reports", GetReportsAsync);
    }

    private static async Task<Ok<DesktopReportInfo[]>> GetReportsAsync(
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        var reports = await reportProvider.GetReportsAsync(cancellationToken);

        return TypedResults.Ok(reports.Select(report => new DesktopReportInfo(report)).ToArray());
    }
}
