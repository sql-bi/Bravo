using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Features.AnalyzeModel;
using Bravo.Core.Features.AnalyzeModel.DataModel;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Host.Diagnostics;
using Bravo.Host.Files;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Features.AnalyzeModel;

internal static class AnalyzeModelEndpoints
{
    /// <summary>
    /// The largest VPAX file or dictionary that the API accepts, which File Explorer shows as 100 MB. The page checks
    /// this limit before it sends a file, because a browser can report a closed connection instead of the host's
    /// response.
    /// </summary>
    public const int MaxFileSize = 100 * 1024 * 1024;

    /// <summary>
    /// The largest request that the API accepts. It holds a VPAX file and its dictionary, and leaves room for what the
    /// form adds to them, such as their names, so that files within the limit are never refused.
    /// </summary>
    public const long MaxRequestSize = 2L * MaxFileSize + 64 * 1024;

    public static void MapAnalyzeModelEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/power-bi/desktop/reports/{reportId}/analyze", AnalyzeDesktopReportAsync);
        endpoints.MapPost("/power-bi/desktop/reports/{reportId}/vpax-files/pick", PickVpaxFileAsync);
        endpoints.MapPost("/power-bi/desktop/reports/{reportId}/vpax-files/{fileId:guid}/save", SaveVpaxFileAsync);
        endpoints.MapPost("/vpax/analyze", AnalyzeVpax)
            // Antiforgery protects requests that a browser authenticates with its cookies. The API accepts only the key
            // in the Authorization header, which a page of another site can't send.
            .DisableAntiforgery()
            // ASP.NET Core writes files over 64 KB to a temporary file, but the page promises that the dictionary is
            // never stored.
            .WithFormOptions(memoryBufferThreshold: MaxFileSize, multipartBodyLengthLimit: MaxFileSize)
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestSize));
    }

    private static async Task<Results<Ok<ModelInfo>, ProblemHttpResult>> AnalyzeDesktopReportAsync(
        string reportId,
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        var result = await reportProvider.GetDaxModelAsync(reportId, cancellationToken);

        return result.ToHttpResult(daxModel => new ModelInfo(new Model(daxModel)));
    }

    private static Results<Ok<ModelInfo>, ProblemHttpResult> AnalyzeVpax(IFormFile file, IFormFile? dictionary)
    {
        using var stream = file.OpenReadStream();
        using var dictionaryStream = dictionary?.OpenReadStream();

        return VpaxFile.Read(stream, dictionaryStream).ToHttpResult(model => new ModelInfo(model));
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
