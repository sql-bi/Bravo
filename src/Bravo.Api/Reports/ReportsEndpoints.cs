using System.Linq;
using Bravo.Core.Reports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.Reports;

internal static class ReportsEndpoints
{
    public static void MapReports(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports", ListReports)
            .WithName(nameof(ListReports))
            .WithTags("Reports")
            .WithSummary(
                "Lists the reports that are open now in Power BI Desktop on this computer, one for each running "
                + "instance of the Windows session of the application. The list is read again at every request, "
                + "in no particular order. It is empty when Power BI Desktop is not running.");
    }

    private static Ok<LocalReportDetails[]> ListReports(ILocalReportSource source)
    {
        var reports = source.GetReports().Select(LocalReportDetails.FromReport).ToArray();

        return TypedResults.Ok(reports);
    }
}
