using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ApplicationInsights;
using Microsoft.ApplicationInsights.Channel;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.ApplicationInsights.WindowsServer.TelemetryChannel;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// The Application Insights SDK, configured to send only the items that it is given.
/// </summary>
/// <remarks>
/// An item that it cannot send is saved in the telemetry store, and a later pipeline on the same folder sends it.
/// </remarks>
internal sealed class TelemetryPipeline : ITelemetryPipeline
{
    private readonly TelemetryConfiguration _configuration;
    private readonly ServerTelemetryChannel _channel;
    private readonly TelemetryClient _client;

    // Set on a thread of the channel, when the ingestion endpoint responds with status 200 to a transmission of
    // this pipeline.
    private volatile bool _hasSent;

    private TelemetryPipeline(TelemetryConfiguration configuration, ServerTelemetryChannel channel)
    {
        _configuration = configuration;
        _channel = channel;
        _client = new TelemetryClient(configuration);

        // The channel calls the handler for the transmissions that it creates from the items of this pipeline, not
        // for a transmission that it loads from the telemetry store.
        _channel.TransmissionStatusEvent = OnTransmissionStatus;
    }

    /// <summary>
    /// Creates the pipeline, and the <paramref name="storageFolder"/> folder if it does not exist.
    /// </summary>
    /// <exception cref="IOException">The folder cannot be created.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder cannot be created.</exception>
    public static TelemetryPipeline Create(string connectionString, string storageFolder)
    {
        // ServerTelemetryChannel does not create StorageFolder: if the folder does not exist, the channel saves
        // nothing and does not fall back to another folder. The defaults of the channel limit the store: once it
        // holds 50 MB, an item that cannot be sent is dropped, and a stored file older than 2 days is deleted
        // unsent, because the ingestion endpoint rejects items that old.
        Directory.CreateDirectory(storageFolder);
        var channel = new ServerTelemetryChannel { StorageFolder = storageFolder };

        // Not TelemetryConfiguration.CreateDefault() or TelemetryConfiguration.Active: they add
        // OperationCorrelationTelemetryInitializer and read the connection string from environment variables. This
        // configuration adds no telemetry initializer and no module: it sends the items it is given, unchanged.
        var configuration = new TelemetryConfiguration
        {
            ConnectionString = connectionString,
            TelemetryChannel = channel,
        };
        channel.Initialize(configuration);

        return new TelemetryPipeline(configuration, channel);
    }

    /// <summary>
    /// Deletes the <paramref name="storageFolder"/> folder and the unsent items in it.
    /// </summary>
    /// <remarks>
    /// Does nothing if the folder does not exist.
    /// </remarks>
    /// <exception cref="IOException">A file in the folder is in use.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder cannot be deleted.</exception>
    public static void DeleteStore(string storageFolder)
    {
        if (Directory.Exists(storageFolder))
        {
            Directory.Delete(storageFolder, recursive: true);
        }
    }

    public void Send(ExceptionTelemetry item)
    {
        _client.TrackException(item);

        // Flush() makes the channel start sending the item now instead of at its next buffer interval, and does
        // not wait for the HTTP request: an exception is often followed by the end of the process.
        _client.Flush();
    }

    /// <summary>
    /// Sends <paramref name="item"/> and waits, for at most <paramref name="timeout"/>, until it is sent or saved
    /// in the telemetry store.
    /// </summary>
    public async Task<TelemetryDelivery> SendAsync(ExceptionTelemetry item, TimeSpan timeout)
    {
        Send(item);
        var isKept = await FlushAsync(timeout, CancellationToken.None).ConfigureAwait(false);

        if (_hasSent)
        {
            return TelemetryDelivery.Sent;
        }

        return isKept ? TelemetryDelivery.Kept : TelemetryDelivery.NotSent;
    }

    public async Task<bool> FlushAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cancellation.CancelAfter(timeout);
        try
        {
            return await _client.FlushAsync(cancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        _configuration.Dispose();

        // TelemetryConfiguration.Dispose() disposes only a channel that it created itself, not one assigned to its
        // TelemetryChannel property.
        _channel.Dispose();
    }

    private void OnTransmissionStatus(object? sender, TransmissionStatusEventArgs e)
    {
        // Only status 200 counts as sent: the endpoint accepted every item of the transmission. After any other
        // status, including 206 for a partially accepted transmission, SendAsync returns Kept or NotSent, from the
        // result of the flush.
        if (e.Response?.StatusCode == 200)
        {
            _hasSent = true;
        }
    }
}
