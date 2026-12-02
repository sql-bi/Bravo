namespace Bravo.Desktop.Telemetry;

/// <summary>
/// The outcome of <see cref="TelemetryPipeline.SendAsync"/>.
/// </summary>
internal enum TelemetryDelivery
{
    /// <summary>
    /// The ingestion endpoint accepted the item.
    /// </summary>
    Sent,

    /// <summary>
    /// The item was saved in the telemetry store.
    /// </summary>
    /// <remarks>
    /// The next start of the application sends it if telemetry is enabled, and deletes it otherwise.
    /// </remarks>
    Kept,

    /// <summary>
    /// The item was neither sent nor saved.
    /// </summary>
    NotSent,
}
