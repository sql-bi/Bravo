using Bravo.Core.Telemetry;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Bravo.Api.Telemetry;

internal static class TelemetryEndpoints
{
    public static void MapTelemetry(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/telemetry", GetTelemetry)
            .WithName(nameof(GetTelemetry))
            .WithTags("Telemetry")
            .WithSummary(
                "Gets the values that the web UI needs to send its own telemetry. Whether the web UI sends "
                + "telemetry is determined by the `telemetryEnabled` option, or by the policy with the same name.");
    }

    private static Ok<TelemetryDetails> GetTelemetry(
        TelemetryCommonProperties properties,
        IOptions<TelemetryOptions> options)
    {
        return TypedResults.Ok(new TelemetryDetails
        {
            ConnectionString = options.Value.ConnectionString,
            UserId = properties.UserId,
            SessionId = properties.SessionId,
            Version = properties.ApplicationVersion,
            Properties = properties.Properties,
        });
    }
}
