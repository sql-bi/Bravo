using System.Collections.Generic;
using Bravo.Core.Telemetry;

namespace Bravo.Api.Telemetry;

// Public, like every type that the API sends or receives: validation and the OpenAPI descriptions are generated
// only for public types.
/// <summary>
/// What the web UI needs to send its own telemetry: the connection string, and the context values that its
/// telemetry items share with the items of the host. The web UI sends telemetry only while a policy or the user
/// setting enables it. The values do not change while the application runs.
/// </summary>
public sealed record TelemetryDetails
{
    /// <summary>
    /// The Application Insights connection string. Its ingestion endpoint has no trailing slash. Absent for a
    /// build that sends no telemetry, such as a development build started without a telemetry endpoint.
    /// </summary>
    public string? ConnectionString { get; init; }

    /// <summary>
    /// The anonymous user ID: a hash of the computer name and the user name.
    /// </summary>
    public required string UserId { get; init; }

    /// <summary>
    /// The ID of this run of the application, the same in the telemetry of the host and of the web UI.
    /// </summary>
    public required string SessionId { get; init; }

    /// <summary>
    /// The version of the application as a user reads it, such as <c>1.1.0</c> or <c>1.1.0-beta.1</c>.
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// The custom properties to add to every telemetry item, by name.
    /// </summary>
    public required IReadOnlyDictionary<string, string> Properties { get; init; }

    internal static TelemetryDetails FromPageTelemetry(PageTelemetry telemetry)
    {
        return new TelemetryDetails
        {
            ConnectionString = telemetry.ConnectionString,
            UserId = telemetry.UserId,
            SessionId = telemetry.SessionId,
            Version = telemetry.Version,
            Properties = telemetry.Properties,
        };
    }
}
