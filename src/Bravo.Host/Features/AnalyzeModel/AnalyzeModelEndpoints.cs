using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Bravo.Core.AnalysisServices.Servers;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Vpax;
using Bravo.Host.DataModel;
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
        MapVpaxFiles<AnalysisServicesModelProvider>(endpoints.MapGroup("/analysis-services/models/{modelId}"));
        MapVpaxFiles<DesktopReportProvider>(endpoints.MapGroup("/power-bi/desktop/reports/{modelId}"));
        MapVpaxFiles<ServiceSemanticModelProvider>(
            endpoints.MapGroup("/power-bi/service/semantic-models/{modelId}"));
    }

    private static void MapVpaxFiles<TProvider>(RouteGroupBuilder group)
        where TProvider : IModelProvider
    {
        group.MapPost("/vpax-files/pick", PickVpaxFileAsync<TProvider>);
        group.MapPost("/vpax-files/{fileId:guid}/save", SaveVpaxFileAsync<TProvider>);
    }

    /// <summary>
    /// Asks the user where to save the VPAX file of a model. Returns no content if the user cancels.
    /// </summary>
    private static async Task<Results<Ok<PickedFileInfo>, NoContent, ProblemHttpResult>> PickVpaxFileAsync<TProvider>(
        [AsParameters] ModelRequest<TProvider> model,
        IFilePicker filePicker,
        PickedFiles pickedFiles,
        CancellationToken cancellationToken)
        where TProvider : IModelProvider
    {
        var fileName = await model.Provider.GetFileNameAsync(model.ModelId, cancellationToken);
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
    /// Saves a model in the VPAX file that the user picked.
    /// </summary>
    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> SaveVpaxFileAsync<TProvider>(
        [AsParameters] ModelRequest<TProvider> model,
        Guid fileId,
        PickedFiles pickedFiles,
        CancellationToken cancellationToken)
        where TProvider : IModelProvider
    {
        var path = pickedFiles.Take(fileId, VpaxFile.FileTypes);
        if (path is null)
        {
            return TypedResults.NotFound();
        }

        var content = await model.Provider.GetVpaxContentAsync(model.ModelId, cancellationToken);
        if (!content.IsSuccess)
        {
            return content.Error.ToBadRequest();
        }

        var result = VpaxFile.Save(path, content.Value, cancellationToken);

        return result.IsSuccess ? TypedResults.NoContent() : result.Error.ToBadRequest();
    }
}
