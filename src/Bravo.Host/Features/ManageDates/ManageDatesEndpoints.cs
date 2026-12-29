using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Features.ManageDates;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Features.ManageDates;

internal static class ManageDatesEndpoints
{
    private const int SampleRowCount = 20;

    public static void MapManageDatesEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var configurations = endpoints.MapGroup("/power-bi/desktop/reports/{reportId}/date-configurations");
        configurations.MapGet("", GetConfigurationsAsync);
        configurations.MapPost("/apply", ApplyAsync);
        configurations.MapPost("/check-table-names", CheckTableNamesAsync);
        configurations.MapPost("/preview", PreviewAsync);
        configurations.MapPost("/sample", GetSampleAsync);
    }

    /// <summary>
    /// Changes a report and stores the options in it. It applies the template to the report as it is now, which may
    /// have changed since the preview.
    /// </summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> ApplyAsync(
        string reportId,
        DateTablesRequest request,
        DateTemplates templates,
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        var update = request.CreateUpdate(templates);
        if (!update.IsSuccess)
        {
            return update.Error.ToBadRequest();
        }

        var result = await reportProvider.UpdateModelAsync(
            reportId,
            model => update.Value.Apply(model, cancellationToken),
            cancellationToken);

        return result.ToHttpResult();
    }

    /// <summary>
    /// Returns the templates that the user can choose. If the report already has date tables, their options come first.
    /// </summary>
    private static async Task<Results<Ok<DateConfigurationInfo[]>, ProblemHttpResult>> GetConfigurationsAsync(
        string reportId,
        DateTemplates templates,
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        var result = await reportProvider.ReadModelAsync(reportId, templates.GetConfigurations, cancellationToken);

        return result.ToHttpResult(configurations => configurations
            .Select(configuration => new DateConfigurationInfo(configuration, templates.Find(configuration)))
            .ToArray());
    }

    /// <summary>
    /// Determines whether Manage Dates can use some names for its tables. Returns the results in the same order.
    /// </summary>
    private static async Task<Results<Ok<TableNameStatus[]>, ProblemHttpResult>> CheckTableNamesAsync(
        string reportId,
        CheckTableNamesRequest request,
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        var result = await reportProvider.ReadModelAsync<TableNameStatus[]>(
            reportId,
            model => request.Names.Select(model.CheckTableName).ToArray(),
            cancellationToken);

        return result.ToHttpResult(statuses => statuses);
    }

    /// <summary>
    /// Returns what a template would change in a report, without changing it.
    /// </summary>
    private static async Task<Results<Ok<ModelChangesInfo>, ProblemHttpResult>> PreviewAsync(
        string reportId,
        DateTablesRequest request,
        DateTemplates templates,
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        var update = request.CreateUpdate(templates);
        if (!update.IsSuccess)
        {
            return update.Error.ToBadRequest();
        }

        var result = await reportProvider.PreviewModelAsync(
            reportId,
            model => update.Value.Preview(model, cancellationToken),
            SampleRowCount,
            cancellationToken);

        return result.ToHttpResult(changes => new ModelChangesInfo(changes));
    }

    /// <summary>
    /// Returns sample rows of the date table that a template would create, or the reason why it can't be applied.
    /// </summary>
    private static async Task<Results<Ok<IReadOnlyList<object>>, ProblemHttpResult>> GetSampleAsync(
        string reportId,
        DateTablesRequest request,
        DateTemplates templates,
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        var update = request.CreateUpdate(templates);
        if (!update.IsSuccess)
        {
            return update.Error.ToBadRequest();
        }

        var result = await reportProvider.PreviewModelAsync(
            reportId,
            model => update.Value.PreviewTables(model, cancellationToken),
            SampleRowCount,
            cancellationToken);

        return result.ToHttpResult(update.Value.GetDateTableRows);
    }
}
