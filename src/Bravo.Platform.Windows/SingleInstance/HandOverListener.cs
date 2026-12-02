using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Telemetry;
using Microsoft.Extensions.Logging;

namespace Bravo.Platform.Windows.SingleInstance;

/// <summary>
/// The pipe server of the single-instance owner: reads the request of one second process at a time and writes
/// the reply.
/// </summary>
public sealed partial class HandOverListener
{
    // A request is usually smaller than the pipe buffer, so a write completes without waiting for the other
    // process to read.
    private const int BufferSize = 4096;

    private static readonly TimeSpan s_recreateDelay = TimeSpan.FromMilliseconds(250);

    private readonly string _pipeName;
    private readonly SingleInstanceOptions _options;
    private readonly IHandOverReceiver _receiver;
    private readonly TimeProvider _timeProvider;
    private readonly IExceptionTelemetry _telemetry;
    private readonly ILogger<HandOverListener> _logger;

    /// <summary>
    /// Takes <paramref name="ownership"/> so that only a process that owns the single instance can create a
    /// listener.
    /// </summary>
    /// <remarks>
    /// The pipe name comes from <see cref="InstanceOwnership.Names"/>.
    /// </remarks>
    public HandOverListener(
        InstanceOwnership ownership,
        SingleInstanceOptions options,
        IHandOverReceiver receiver,
        TimeProvider timeProvider,
        IExceptionTelemetry telemetry,
        ILogger<HandOverListener> logger)
    {
        ArgumentNullException.ThrowIfNull(ownership);

        _pipeName = ownership.Names.PipeName;
        _options = options;
        _receiver = receiver;
        _timeProvider = timeProvider;
        _telemetry = telemetry;
        _logger = logger;
    }

    /// <summary>
    /// Listens until <paramref name="cancellationToken"/> is canceled.
    /// </summary>
    /// <remarks>
    /// If the pipe cannot be created, it logs a warning and returns: the application keeps running as the owner,
    /// and a second process cannot deliver its request.
    /// </remarks>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            // Each pipe gets an Activity of its own, so that the log records of its failures have a trace ID of
            // their own.
            using var activity = new Activity("Bravo.HandOver").Start();

            NamedPipeServerStream pipe;
            try
            {
                pipe = CreatePipe();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                LogPipeUnavailable(exception, _pipeName);
                _telemetry.Track(exception);
                return;
            }

            await using (pipe.ConfigureAwait(false))
            {
                await ServeAsync(pipe, cancellationToken).ConfigureAwait(false);
            }

            try
            {
                await Task.Delay(s_recreateDelay, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private NamedPipeServerStream CreatePipe()
    {
        // FirstPipeInstance makes the creation fail when a pipe with this name already exists: the owner then
        // runs without a pipe (see RunAsync) instead of becoming a second server of a pipe that another process
        // created. CurrentUserOnly accepts only clients of the same user at the same elevation level.
        const PipeOptions Options =
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance;

        return new NamedPipeServerStream(
            _pipeName,
            PipeDirection.InOut,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            Options,
            inBufferSize: BufferSize,
            outBufferSize: BufferSize);
    }

    /// <summary>
    /// Serves one client after another on the same pipe.
    /// </summary>
    /// <remarks>
    /// Returns when the listener is canceled, or when the pipe failed and must be created again.
    /// </remarks>
    private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                await pipe.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException exception)
            {
                LogConnectionFailed(exception);
                _telemetry.Track(exception);
                return;
            }

            await ExchangeAsync(pipe, cancellationToken).ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                pipe.Disconnect();
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                LogConnectionFailed(exception);
                _telemetry.Track(exception);
                return;
            }
        }
    }

    private async Task ExchangeAsync(NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        // ExchangeTimeout bounds each exchange: a client that connects and then stalls cannot keep the pipe from
        // the next client.
        using var timeout = new CancellationTokenSource(_options.ExchangeTimeout, _timeProvider);
        using var exchange = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            var reply = await ReadRequestAsync(pipe, exchange.Token).ConfigureAwait(false);
            await pipe.WriteAsync(new[] { (byte)reply }, exchange.Token).ConfigureAwait(false);
            await WaitForClientToCloseAsync(pipe, exchange.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                LogExchangeFailed(exception);
                _telemetry.Track(exception);
            }
        }
    }

    private async Task<HandOverReply> ReadRequestAsync(Stream pipe, CancellationToken cancellationToken)
    {
        var header = new byte[HandOverFrame.HeaderLength];
        await pipe.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);

        var (version, payloadLength) = HandOverFrame.ReadHeader(header);
        if (version != HandOverFrame.Version)
        {
            return HandOverReply.UnsupportedVersion;
        }

        if (payloadLength <= 0)
        {
            return HandOverReply.InvalidRequest;
        }

        if (payloadLength > _options.MaxPayloadBytes)
        {
            return HandOverReply.PayloadTooLarge;
        }

        var payload = new byte[payloadLength];
        await pipe.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);

        return _receiver.Receive(payload);
    }

    private static async Task WaitForClientToCloseAsync(Stream pipe, CancellationToken cancellationToken)
    {
        // Disconnect discards the bytes that the client has not read yet, so the server waits until the client has
        // read the reply and closed its end of the pipe. The loop also drains the bytes that the client sent after
        // a header that the server rejected.
        var discarded = new byte[BufferSize];
        while (await pipe.ReadAsync(discarded, cancellationToken).ConfigureAwait(false) > 0)
        {
        }
    }
}
