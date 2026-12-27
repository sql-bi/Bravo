using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Features.FormatDax;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Features.FormatDax;

internal static class FormatDaxEndpoints
{
    public static void MapFormatDaxEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/dax/format", FormatAsync);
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
}
