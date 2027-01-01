using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Bravo.Core.AnalysisServices.Servers;
using Bravo.Core.Features.ExportData;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;
using Bravo.Host.DataModel;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Features.ExportData;

internal static class ExportDataEndpoints
{
    public static void MapExportDataEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapExports<AnalysisServicesModelProvider>(endpoints.MapGroup("/analysis-services/models/{modelId}"));
        MapExports<DesktopReportProvider>(endpoints.MapGroup("/power-bi/desktop/reports/{modelId}"));
        MapExports<ServiceSemanticModelProvider>(endpoints.MapGroup("/power-bi/service/semantic-models/{modelId}"));
        endpoints.MapGet("/exports/{exportId:guid}", GetExport);
        endpoints.MapPost("/exports/{exportId:guid}/open", OpenExport);
        endpoints.MapPost("/exports/{exportId:guid}/run", RunExportAsync);
    }

    private static void MapExports<TProvider>(RouteGroupBuilder group)
        where TProvider : IModelProvider
    {
        group.MapPost("/csv-exports", CreateCsvExportAsync<TProvider>);
        group.MapPost("/excel-exports", CreateExcelExportAsync<TProvider>);
    }

    /// <summary>
    /// Asks the user to pick a folder, and creates an export of some tables to it. Returns no content if the user
    /// cancels.
    /// </summary>
    private static async Task<Results<Ok<ExportInfo>, NoContent, BadRequest, ProblemHttpResult>>
        CreateCsvExportAsync<TProvider>(
            [AsParameters] ModelRequest<TProvider> model,
            CreateCsvExportRequest request,
            // Without this attribute, a host whose program adds no file picker, as in some tests, doesn't start.
            [FromServices] IFilePicker filePicker,
            Exports exports,
            CancellationToken cancellationToken)
        where TProvider : IModelProvider
    {
        // The page never sends such a delimiter.
        if (request.Options.Delimiter is { } delimiter && !CsvOptions.IsValidDelimiter(delimiter))
        {
            return TypedResults.BadRequest();
        }

        var files = await model.Provider.ReadTablesAsync(
            model.ModelId,
            reader => TableFile.Create(request.TableNames, reader.TableNames),
            cancellationToken);
        if (!files.IsSuccess)
        {
            return files.Error.ToBadRequest();
        }

        var fileNames = files.Value.Select(file => file.FileName).ToArray();
        var folder = await filePicker.PickSaveFolderAsync(fileNames, cancellationToken);
        if (folder is null)
        {
            return TypedResults.NoContent();
        }

        var export = new CsvExport(
            model.Provider,
            model.ModelId,
            files.Value,
            folder,
            request.Options.ToCsvOptions());

        return TypedResults.Ok(new ExportInfo(exports.Add(export)));
    }

    /// <summary>
    /// Asks the user to pick a workbook, and creates an export of some tables to it. Returns no content if the user
    /// cancels.
    /// </summary>
    private static async Task<Results<Ok<ExportInfo>, NoContent, ProblemHttpResult>> CreateExcelExportAsync<TProvider>(
        [AsParameters] ModelRequest<TProvider> model,
        CreateExcelExportRequest request,
        // Without this attribute, a host whose program adds no file picker, as in some tests, doesn't start.
        [FromServices] IFilePicker filePicker,
        Exports exports,
        CancellationToken cancellationToken)
        where TProvider : IModelProvider
    {
        var includeSummary = request.Options.IncludeSummary;
        var sheets = await model.Provider.ReadTablesAsync(
            model.ModelId,
            reader => TableSheet.Create(request.TableNames, reader.TableNames, includeSummary),
            cancellationToken);
        if (!sheets.IsSuccess)
        {
            return sheets.Error.ToBadRequest();
        }

        var fileName = await model.Provider.GetFileNameAsync(model.ModelId, cancellationToken);
        if (!fileName.IsSuccess)
        {
            return fileName.Error.ToBadRequest();
        }

        var path = await filePicker.PickSaveFileAsync(
            [FileType.Xlsx],
            fileName.Value,
            ExcelExport.ValidatePath,
            cancellationToken);
        if (path is null)
        {
            return TypedResults.NoContent();
        }

        // If the file exists, the user has just agreed to replace it.
        var export = new ExcelExport(
            model.Provider,
            model.ModelId,
            sheets.Value,
            path,
            overwrite: File.Exists(path),
            includeSummary);

        return TypedResults.Ok(new ExportInfo(exports.Add(export)));
    }

    /// <summary>
    /// Returns the table that an export is writing and its rows so far. Returns no content before the first table.
    /// </summary>
    private static Results<Ok<ExportedTableInfo>, NoContent, NotFound> GetExport(Guid exportId, Exports exports)
    {
        var export = exports.Find(exportId);
        if (export is null)
        {
            return TypedResults.NotFound();
        }

        return export.CurrentTable is { } table
            ? TypedResults.Ok(new ExportedTableInfo(table))
            : TypedResults.NoContent();
    }

    /// <summary>
    /// Runs an export and returns its tables. Aborting the request cancels the export.
    /// </summary>
    private static async Task<Results<Ok<ExportedTableInfo[]>, NotFound, ProblemHttpResult>> RunExportAsync(
        Guid exportId,
        Exports exports,
        CancellationToken cancellationToken)
    {
        var export = exports.Start(exportId);
        if (export is null)
        {
            return TypedResults.NotFound();
        }

        var tables = await export.RunAsync(cancellationToken);

        return tables.IsSuccess
            ? TypedResults.Ok(tables.Value.Select(table => new ExportedTableInfo(table)).ToArray())
            : tables.Error.ToBadRequest();
    }

    /// <summary>
    /// Shows the user the workbook or the folder of an export.
    /// </summary>
    private static Results<NoContent, NotFound, ProblemHttpResult> OpenExport(
        Guid exportId,
        Exports exports,
        IFileLauncher fileLauncher)
    {
        var export = exports.Find(exportId);
        if (export is null)
        {
            return TypedResults.NotFound();
        }

        var result = export.Open(fileLauncher);

        return result.IsSuccess ? TypedResults.NoContent() : result.Error.ToBadRequest();
    }
}
