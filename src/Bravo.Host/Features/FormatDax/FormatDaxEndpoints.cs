using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Features.FormatDax;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Features.FormatDax;

internal static class FormatDaxEndpoints
{
    public static void MapFormatDaxEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // ASP.NET Core refuses requests over 30 MB, but a model can have thousands of measures.
        endpoints.MapPost("/dax/format", FormatAsync)
            .WithMetadata(new DisableRequestSizeLimitAttribute());
        endpoints.MapPost("/measure-updates/{updateId:guid}/cancel", CancelUpdateAsync);
        endpoints.MapPatch("/power-bi/desktop/reports/{reportId}/measures", UpdateMeasuresAsync)
            .WithMetadata(new DisableRequestSizeLimitAttribute());
    }

    /// <summary>
    /// Asks the engine to discard an update. The response to the update says how it ended.
    /// </summary>
    private static async Task<NoContent> CancelUpdateAsync(Guid updateId, MeasureUpdates updates)
    {
        await updates.CancelAsync(updateId);

        return TypedResults.NoContent();
    }

    /// <summary>
    /// Formats expressions with the DAX Formatter service. Returns the results in the same order.
    /// </summary>
    private static async Task<Results<Ok<FormattedExpressionInfo[]>, ProblemHttpResult>> FormatAsync(
        FormatDaxRequest request,
        DaxFormatter formatter,
        CancellationToken cancellationToken)
    {
        var result = await formatter.FormatAsync(
            request.Expressions,
            request.Options.ToFormatOptions(),
            request.Source.ToModelSource(),
            cancellationToken);

        return result.ToHttpResult(
            expressions => expressions.Select(expression => new FormattedExpressionInfo(expression)).ToArray());
    }

    /// <summary>
    /// Writes formatted expressions to the measures of a report. Returns the measures that worked before but no longer
    /// do, or no content if the update was canceled and nothing was written.
    /// </summary>
    private static async Task<Results<Ok<BrokenMeasureInfo[]>, NoContent, ProblemHttpResult>>
        UpdateMeasuresAsync(
            string reportId,
            UpdateMeasuresRequest request,
            DesktopReportProvider reportProvider,
            MeasureUpdates updates,
            CancellationToken cancellationToken)
    {
        var update = request.ToMeasureUpdate();
        try
        {
            var measures = await updates.RunAsync(
                request.Id,
                token => reportProvider.UpdateModelAsync(reportId, update.Apply, token),
                cancellationToken);
            if (!measures.IsSuccess)
            {
                return measures.Error.ToBadRequest();
            }

            var brokenMeasures = measures.Value
                .Where(measure => measure.NewError is not null)
                .Select(measure => new BrokenMeasureInfo(measure.TableName, measure.Name, measure.NewError!));

            return TypedResults.Ok(brokenMeasures.ToArray());
        }
        catch (OperationCanceledException)
        {
            return TypedResults.NoContent();
        }
    }
}
