using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Vpax;
using Bravo.Host.Diagnostics;
using Bravo.Host.Files;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Features.AnalyzeModel;

internal static class AnalyzeModelEndpoints
{
    public static void MapAnalyzeModelEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/power-bi/desktop/reports/{reportId}/vpax-files/pick", PickVpaxFileAsync);
        endpoints.MapPost("/power-bi/desktop/reports/{reportId}/vpax-files/{fileId:guid}/save", SaveVpaxFileAsync);
    }

    /// <summary>
    /// Asks the user where to save the VPAX file of a report. Returns no content if the user cancels.
    /// </summary>
    private static async Task<Results<Ok<PickedFileInfo>, NoContent, ProblemHttpResult>> PickVpaxFileAsync(
        string reportId,
        DesktopReportProvider reportProvider,
        IFilePicker filePicker,
        PickedFiles pickedFiles,
        CancellationToken cancellationToken)
    {
        var fileName = reportProvider.GetFileName(reportId);
        if (!fileName.IsSuccess)
        {
            return fileName.Error.ToBadRequest();
        }

        var path = await filePicker.PickSaveFileAsync(
            VpaxFile.FileTypes,
            fileName.Value,
            VpaxFile.ValidatePath,
            cancellationToken);

        return path is null
            ? TypedResults.NoContent()
            : TypedResults.Ok(new PickedFileInfo(pickedFiles.Add(path)));
    }

    /// <summary>
    /// Saves the model of a report in the VPAX file that the user picked.
    /// </summary>
    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> SaveVpaxFileAsync(
        string reportId,
        Guid fileId,
        PickedFiles pickedFiles,
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        var path = pickedFiles.Take(fileId, VpaxFile.FileTypes);
        if (path is null)
        {
            return TypedResults.NotFound();
        }

        var content = await reportProvider.GetVpaxContentAsync(reportId, cancellationToken);
        if (!content.IsSuccess)
        {
            return content.Error.ToBadRequest();
        }

        var result = VpaxFile.Save(path, content.Value, cancellationToken);

        return result.IsSuccess ? TypedResults.NoContent() : result.Error.ToBadRequest();
    }
}
