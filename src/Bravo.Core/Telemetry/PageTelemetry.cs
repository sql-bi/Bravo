using System.Collections.Generic;

namespace Bravo.Core.Telemetry;

/// <summary>
/// What the web UI needs to send its own telemetry: the connection string, and the context values that its
/// telemetry items share with the items of the host.
/// </summary>
/// <remarks>
/// The values do not change while the application runs.
/// </remarks>
public sealed record PageTelemetry
{
    /// <summary>
    /// The Application Insights connection string, or <see langword="null"/> for a build that sends no telemetry.
    /// </summary>
    public string? ConnectionString { get; init; }

    public required string UserId { get; init; }

    public required string SessionId { get; init; }

    /// <summary>
    /// The semantic version of the build.
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// The custom properties added to every telemetry item, by name.
    /// </summary>
    public required IReadOnlyDictionary<string, string> Properties { get; init; }
}
