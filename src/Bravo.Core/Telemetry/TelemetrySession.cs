using System;

namespace Bravo.Core.Telemetry;

/// <summary>
/// Represents a single application run in telemetry. Every telemetry item that the host and the web UI send
/// during the run has the session ID.
/// </summary>
/// <param name="Id">The session ID.</param>
public sealed record TelemetrySession(string Id)
{
    /// <summary>
    /// Creates a session with a new GUID as its ID.
    /// </summary>
    public static TelemetrySession Create()
    {
        return new TelemetrySession(Guid.NewGuid().ToString());
    }
}
