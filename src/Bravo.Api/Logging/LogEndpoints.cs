using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.Logging;

internal static class LogEndpoints
{
    public static void MapLog(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/log", GetLog)
            .WithName(nameof(GetLog))
            .WithTags("Log")
            .WithSummary("Gets the host log records that follow a record number, from the most recent records that the host keeps.")
            .ProducesValidationProblem();
    }

    private static Ok<LogBatch> GetLog(
        LogBuffer buffer,
        [Description("The number of the last record already read. If omitted, the response has every record still held.")]
        [Range(0, int.MaxValue)]
        int after = 0)
    {
        return TypedResults.Ok(buffer.Read(after));
    }
}
