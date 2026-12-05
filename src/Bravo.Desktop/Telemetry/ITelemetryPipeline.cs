using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Telemetry;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// Sends telemetry items to Application Insights.
/// </summary>
/// <remarks>
/// <see cref="IDisposable.Dispose"/> discards the items that haven't been sent yet. Call
/// <see cref="FlushAsync"/> first to send them or to store them for a later run.
/// </remarks>
internal interface ITelemetryPipeline : IDisposable
{
    /// <summary>
    /// Queues an exception telemetry item, which is sent in the background.
    /// </summary>
    /// <param name="exceptions">The exception and its inner exceptions, with personal data already redacted.</param>
    /// <param name="properties">The values that all telemetry items in the run have in common.</param>
    /// <param name="operationId">
    /// The failed operation's trace ID, which its log records also have, or <see langword="null"/>.
    /// </param>
    void TrackException(
        IReadOnlyList<ExceptionDetails> exceptions,
        TelemetryCommonProperties properties,
        string? operationId);

    /// <summary>
    /// Waits until the queued items have been sent or stored in the storage directory.
    /// </summary>
    /// <returns>
    /// <see langword="false"/> if an item was neither sent nor stored within <paramref name="timeout"/>, or if
    /// <paramref name="cancellationToken"/> was canceled.
    /// </returns>
    Task<bool> FlushAsync(TimeSpan timeout, CancellationToken cancellationToken);
}
