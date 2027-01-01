using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Host.Diagnostics;
using Bravo.Host.Files;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.PowerBI.Desktop;

internal static class DesktopFileEndpoints
{
    public static void MapDesktopFileEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/power-bi/desktop/files/pick", PickFileAsync);
        endpoints.MapPost("/power-bi/desktop/files/{fileId:guid}/open", OpenFileAsync);
    }

    /// <summary>
    /// Asks the user for a PBIX file. Returns no content if the user cancels.
    /// </summary>
    private static async Task<Results<Ok<PickedFileInfo>, NoContent>> PickFileAsync(
        IFilePicker filePicker,
        PickedFiles pickedFiles,
        CancellationToken cancellationToken)
    {
        var path = await filePicker.PickFileAsync([FileType.Pbix], cancellationToken);

        return path is null
            ? TypedResults.NoContent()
            : TypedResults.Ok(new PickedFileInfo(pickedFiles.Add(path)));
    }

    /// <summary>
    /// Opens a file that the user picked and returns its report. Returns no content if the user closes Power BI Desktop
    /// before the report has loaded.
    /// </summary>
    private static async Task<Results<Ok<DesktopReportInfo>, NoContent, NotFound, ProblemHttpResult>> OpenFileAsync(
        Guid fileId,
        PickedFiles pickedFiles,
        DesktopFileOpener fileOpener,
        CancellationToken cancellationToken)
    {
        var path = pickedFiles.Take(fileId, FileType.Pbix);
        if (path is null)
        {
            return TypedResults.NotFound();
        }

        var result = await fileOpener.OpenAsync(path, cancellationToken);
        if (result.IsSuccess)
        {
            return TypedResults.Ok(new DesktopReportInfo(result.Value));
        }

        return result.Error == DesktopReportErrors.ReportClosed
            ? TypedResults.NoContent()
            : result.Error.ToBadRequest();
    }
}
