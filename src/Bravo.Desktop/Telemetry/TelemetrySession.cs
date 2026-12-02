using System;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// The telemetry session of one run of the application.
/// </summary>
/// <remarks>
/// The telemetry items of the host and of the web UI, and the crash report of the run, carry its ID.
/// </remarks>
/// <param name="Id">A random GUID, created for each run.</param>
internal sealed record TelemetrySession(string Id)
{
    public static TelemetrySession Start()
    {
        return new TelemetrySession(Guid.NewGuid().ToString());
    }
}
