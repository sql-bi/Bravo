using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Telemetry;
using Microsoft.ApplicationInsights;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.ApplicationInsights.Extensibility.Implementation;
using Microsoft.ApplicationInsights.WindowsServer.TelemetryChannel;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// The Application Insights SDK, configured to send only the items that the application gives it.
/// </summary>
/// <remarks>
/// An item that can't be sent is stored in the storage directory, and a later pipeline with the same directory
/// sends it.
/// </remarks>
internal sealed class TelemetryPipeline : ITelemetryPipeline
{
    private readonly TelemetryConfiguration _configuration;
    private readonly ServerTelemetryChannel _channel;
    private readonly TelemetryClient _client;

    // The flushes that TrackException started and that haven't completed.
    private readonly List<Task<bool>> _flushes = [];

    private TelemetryPipeline(TelemetryConfiguration configuration, ServerTelemetryChannel channel)
    {
        _configuration = configuration;
        _channel = channel;
        _client = new TelemetryClient(configuration);
    }

    /// <summary>
    /// Creates a pipeline, and the storage directory if it doesn't exist.
    /// </summary>
    /// <exception cref="IOException">The storage directory can't be created.</exception>
    /// <exception cref="UnauthorizedAccessException">The storage directory can't be created.</exception>
    public static TelemetryPipeline Create(string connectionString, string storageDirectory)
    {
        // The channel doesn't create its storage folder. If the folder doesn't exist, the channel stores nothing
        // and uses no other folder. With its default settings, the channel stores at most 50 MB and deletes a
        // stored file after two days, because the ingestion endpoint rejects items that are older.
        Directory.CreateDirectory(storageDirectory);
        var channel = new ServerTelemetryChannel { StorageFolder = storageDirectory };

        // Don't use TelemetryConfiguration.CreateDefault() or TelemetryConfiguration.Active. They add a
        // telemetry initializer and read the connection string from an environment variable. This
        // configuration has no initializers and no modules, so the SDK sends each item as it's given.
        var configuration = new TelemetryConfiguration
        {
            ConnectionString = connectionString,
            TelemetryChannel = channel,
        };
        channel.Initialize(configuration);

        return new TelemetryPipeline(configuration, channel);
    }

    /// <summary>
    /// Deletes the storage directory and the unsent items in it. Does nothing if the directory doesn't exist.
    /// </summary>
    /// <exception cref="IOException">A file in the directory is in use.</exception>
    /// <exception cref="UnauthorizedAccessException">The directory can't be deleted.</exception>
    public static void DeleteStorage(string storageDirectory)
    {
        if (Directory.Exists(storageDirectory))
        {
            Directory.Delete(storageDirectory, recursive: true);
        }
    }

    public void TrackException(
        IReadOnlyList<ExceptionDetails> exceptions,
        TelemetryCommonProperties properties,
        string? operationId)
    {
        _client.TrackException(CreateExceptionTelemetry(exceptions, properties, operationId));

        // Start sending now rather than at the channel's next interval, because the process often exits soon
        // after an exception. The flush takes the item from the channel's buffer and hands it to the
        // transmitter on a thread-pool thread, so a later flush can find the buffer empty before the item has
        // reached the transmitter. FlushAsync therefore also waits for the flushes started here.
        var flush = _client.FlushAsync(CancellationToken.None);
        lock (_flushes)
        {
            _flushes.RemoveAll(task => task.IsCompleted);
            _flushes.Add(flush);
        }
    }

    public async Task<bool> FlushAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        Task<bool>[] started;
        lock (_flushes)
        {
            started = [.. _flushes];
        }

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cancellation.CancelAfter(timeout);
        try
        {
            var flushed = await _client.FlushAsync(cancellation.Token).ConfigureAwait(false);
            var startedFlushed = await Task.WhenAll(started).WaitAsync(cancellation.Token).ConfigureAwait(false);

            return flushed && startedFlushed.All(result => result);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        _configuration.Dispose();

        // The configuration disposes only a channel that it created itself, not one that was assigned to it.
        _channel.Dispose();
    }

    // Create the item from exception details, never from an Exception. The SDK would convert the exception
    // itself and send its message and its source file paths without redaction.
    private static ExceptionTelemetry CreateExceptionTelemetry(
        IReadOnlyList<ExceptionDetails> exceptions,
        TelemetryCommonProperties properties,
        string? operationId)
    {
        var details = exceptions.Select(exception => new ExceptionDetailsInfo(
            exception.Id,
            exception.OuterId,
            exception.TypeName,
            exception.Message,
            exception.HasFullStack,
            stack: null,
            exception.StackFrames.Select(frame => new StackFrame(
                frame.Assembly,
                frame.FileName,
                frame.Level,
                frame.Line,
                frame.Method))));
        var telemetry = new ExceptionTelemetry(
            details,
            severityLevel: null,
            problemId: null,
            new Dictionary<string, string>(properties.Properties),
            new Dictionary<string, double>());

        var context = telemetry.Context;
        context.User.Id = properties.UserId;
        context.Session.Id = properties.SessionId;
        context.Device.OperatingSystem = properties.OperatingSystem;
        context.Component.Version = properties.ApplicationVersion;
        context.Operation.Id = operationId;

        // Set both values. The SDK sets an empty role instance to the computer's host name, and it does the
        // same for an empty node name when the role instance has a value.
        context.Cloud.RoleInstance = properties.RoleInstance;
        context.GetInternalContext().NodeName = properties.RoleInstance;

        return telemetry;
    }
}
