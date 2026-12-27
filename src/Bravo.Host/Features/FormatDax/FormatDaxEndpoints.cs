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
        endpoints.MapPatch("/power-bi/desktop/reports/{reportId}/measures", UpdateMeasuresAsync)
            .WithMetadata(new DisableRequestSizeLimitAttribute());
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
    /// do.
    /// </summary>
    private static async Task<Results<Ok<BrokenMeasureInfo[]>, ProblemHttpResult>> UpdateMeasuresAsync(
        string reportId,
        UpdateMeasuresRequest request,
        DesktopReportProvider reportProvider,
        CancellationToken cancellationToken)
    {
        var update = request.ToMeasureUpdate();
        var result = await reportProvider.UpdateModelAsync(reportId, update.Apply, cancellationToken);

        return result.ToHttpResult(measures => measures
            .Where(measure => measure.NewError is not null)
            .Select(measure => new BrokenMeasureInfo(measure.TableName, measure.Name, measure.NewError!))
            .ToArray());
    }
}
