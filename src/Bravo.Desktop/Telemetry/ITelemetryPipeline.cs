using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ApplicationInsights.DataContracts;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// Sends the telemetry items of the host.
/// </summary>
/// <remarks>
/// <see cref="IDisposable.Dispose"/> discards the items that are not sent yet: call <see cref="FlushAsync"/> first
/// to send them or to save them in the telemetry store.
/// </remarks>
internal interface ITelemetryPipeline : IDisposable
{
    /// <summary>
    /// Passes <paramref name="item"/> to the telemetry channel, which sends it in the background.
    /// </summary>
    void Send(ExceptionTelemetry item);

    /// <summary>
    /// Waits, for at most <paramref name="timeout"/>, until the items that the channel holds are sent or saved in
    /// the telemetry store.
    /// </summary>
    /// <returns>
    /// <see langword="false"/> if an item was neither sent nor saved in that time, or if
    /// <paramref name="cancellationToken"/> was canceled.
    /// </returns>
    Task<bool> FlushAsync(TimeSpan timeout, CancellationToken cancellationToken);
}
