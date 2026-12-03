using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.PowerBI.Desktop;

internal static class DesktopReportsEndpoints
{
    private const string Tag = "Power BI Desktop";

    public static void MapDesktopReports(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/power-bi/desktop/reports", ListDesktopReports)
            .WithName(nameof(ListDesktopReports))
            .WithTags(Tag)
            .WithSummary(
                "Lists the reports that are open now in Power BI Desktop on this computer, one for each running "
                + "instance of the Windows session of the application. The list is read again at every request, "
                + "in no particular order: the host then connects to the Analysis Services engine of each report "
                + "to read its database. It is empty when Power BI Desktop is not running. When Windows does not "
                + "list the processes, the answer is the error DesktopReportsListFailed.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        routes.MapPost("/power-bi/desktop/reports/open", OpenDesktopReportAsync)
            .WithName("OpenDesktopReport")
            .WithTags(Tag)
            .WithSummary(
                "Opens a Power BI Desktop file with the program that Windows associates with .pbix, and answers "
                + "with the report of the file, as the list of the reports gives it, once Power BI Desktop has "
                + "loaded the file: in any connection mode, such as the one of a report with a live connection. "
                + "The answer has no report when Power BI Desktop closes before it shows the report, as when the "
                + "user closes it while it loads the file. The request lasts as long as the loading, at most five "
                + "minutes: then the answer is the error DesktopReportOpenTimedOut. Aborting the request stops the "
                + "wait, not Power BI Desktop. When the file does not exist, or Windows does not start the "
                + "program, the answer is the error DesktopReportOpenFailed.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static Ok<DesktopReportDetails[]> ListDesktopReports(IDesktopReportSource source)
    {
        var reports = source.GetReports().Select(DesktopReportDetails.FromReport).ToArray();

        return TypedResults.Ok(reports);
    }

    private static async Task<Ok<OpenedDesktopReport>> OpenDesktopReportAsync(
        OpenDesktopReportRequest request,
        DesktopReportOpening opening,
        CancellationToken cancellationToken)
    {
        var report = await opening.OpenAsync(request.Path, cancellationToken).ConfigureAwait(false);
        if (report is null)
        {
            return TypedResults.Ok(new OpenedDesktopReport());
        }

        return TypedResults.Ok(new OpenedDesktopReport { Report = DesktopReportDetails.FromReport(report) });
    }
}
