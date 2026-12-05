using System.Collections.Generic;

namespace Bravo.Api.Telemetry;

/// <summary>
/// The values that the web UI needs to send its own telemetry: the connection string, and the values that its
/// telemetry items have in common with the items that the host sends. The web UI sends telemetry only if
/// telemetry is enabled by policy or by the user option. The values don't change while the application is
/// running.
/// </summary>
public sealed record TelemetryDetails
{
    /// <summary>
    /// The Application Insights connection string. The ingestion endpoint in it has no trailing slash. Omitted
    /// if the build sends no telemetry, such as a development build that was started without a telemetry
    /// endpoint.
    /// </summary>
    public string? ConnectionString { get; init; }

    /// <summary>
    /// The anonymous user ID, which is a hash of the computer name and the user name.
    /// </summary>
    public required string UserId { get; init; }

    /// <summary>
    /// The ID of this run of the application. The host and the web UI send the same session ID.
    /// </summary>
    public required string SessionId { get; init; }

    /// <summary>
    /// The application version as shown to the user, such as <c>1.1.0</c> or <c>1.1.0-beta.1</c>.
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// The custom properties to add to every telemetry item, by name.
    /// </summary>
    public required IReadOnlyDictionary<string, string> Properties { get; init; }
}
