using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.Events;

internal static class EventsEndpoints
{
    public static void MapEvents(this IEndpointRouteBuilder routes)
    {
        // The web UI uses long polling instead of server-sent events. OpenAPI 3.1 can't describe the items of an
        // event stream, so the event types would be missing from the document and from the generated TypeScript
        // client.
        routes.MapGet("/events", GetEventsAsync)
            .WithName("GetEvents")
            .WithTags("Events")
            .WithSummary("Gets the host events that follow an event number, waiting for the next event if there are none.")
            .ProducesValidationProblem();
    }

    private static async Task<Ok<EventBatch>> GetEventsAsync(
        HostEventBuffer buffer,
        CancellationToken cancellationToken,
        [Description("The number of the last event already read. If omitted, the response has every event still held.")]
        [Range(0, int.MaxValue)]
        int after = 0)
    {
        var batch = await buffer.ReadAsync(after, cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(batch);
    }
}
