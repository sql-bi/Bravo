using System.Linq;
using Bravo.Core.PowerBI.Desktop;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.PowerBI.Desktop;

internal static class DesktopReportsEndpoints
{
    public static void MapDesktopReports(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/power-bi/desktop/reports", ListDesktopReports)
            .WithName(nameof(ListDesktopReports))
            .WithTags("Power BI Desktop")
            .WithSummary(
                "Lists the reports that are open now in Power BI Desktop on this computer, one for each running "
                + "instance of the Windows session of the application. The list is read again at every request, "
                + "in no particular order: the host then connects to the Analysis Services engine of each report "
                + "to read its database. It is empty when Power BI Desktop is not running. When Windows does not "
                + "list the processes, the answer is the error DesktopReportsListFailed.")
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static Ok<DesktopReportDetails[]> ListDesktopReports(IDesktopReportSource source)
    {
        var reports = source.GetReports().Select(DesktopReportDetails.FromReport).ToArray();

        return TypedResults.Ok(reports);
    }
}
