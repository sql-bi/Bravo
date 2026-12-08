using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBIDesktop;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.PowerBIDesktop;

internal static class PowerBIDesktopEndpoints
{
    private const string Tag = "Power BI Desktop";

    public static void MapPowerBIDesktop(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/power-bi/desktop/reports", ListDesktopReports)
            .WithName(nameof(ListDesktopReports))
            .WithTags(Tag)
            .WithSummary(
                "Lists the reports that are open in Power BI Desktop on this computer, one for each running instance in "
                + "the application's Windows session, in no particular order. The host reads the list again for every "
                + "request and connects to the Analysis Services instance of each report to read its database. The list "
                + "is empty if Power BI Desktop isn't running. If Windows can't list the processes or the TCP listeners, "
                + "the host returns the DesktopReportsListFailed error.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        routes.MapPost("/power-bi/desktop/reports/open", OpenDesktopReportAsync)
            .WithName("OpenDesktopReport")
            .WithTags(Tag)
            .WithSummary(
                "Opens a Power BI Desktop file with the program that Windows associates with .pbix files, waits until "
                + "Power BI Desktop has loaded the file, and returns its report as the list of reports returns it. The "
                + "report can be in any connection mode, for example the mode of a report with a live connection. The "
                + "response has no report if Power BI Desktop closes before it shows the report, for example because the "
                + "user closes it while it loads the file. Aborting the request stops the wait but not Power BI Desktop. "
                + "If the file doesn't exist or Windows can't start the program, the host returns the "
                + "DesktopReportOpenFailed error. If Power BI Desktop doesn't show the report within five minutes, the "
                + "host returns the DesktopReportOpenTimedOut error.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static Ok<DesktopReportDetails[]> ListDesktopReports(IPowerBIDesktopReportSource reportSource)
    {
        var reports = reportSource.GetReports().Select(DesktopReportDetails.FromReport).ToArray();

        return TypedResults.Ok(reports);
    }

    private static async Task<Ok<OpenedDesktopReport>> OpenDesktopReportAsync(
        OpenDesktopReportRequest request,
        IPowerBIDesktopLauncher launcher,
        CancellationToken cancellationToken)
    {
        var report = await launcher.OpenFileAsync(request.Path, cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(new OpenedDesktopReport { Report = report is null ? null : DesktopReportDetails.FromReport(report) });
    }
}
