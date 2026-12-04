using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bravo.Api.Events;

/// <summary>
/// Stores the most recent host events in memory and implements the long polling behind <c>GET /events</c>.
/// Events are numbered from 1 in the order in which they're published. A read that has nothing new to return
/// waits for the next event.
/// </summary>
internal sealed class HostEventBuffer
{
    private readonly Lock _lock = new();
    private readonly Queue<HostEvent> _events;
    private readonly int _capacity;
    private readonly TimeSpan _pollTimeout;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationToken _applicationStopping;
    private TaskCompletionSource _appended = CreateSignal();
    private int _lastNumber;

    public HostEventBuffer(
        IOptions<HostEventBufferOptions> options,
        TimeProvider timeProvider,
        IHostApplicationLifetime lifetime)
    {
        _capacity = options.Value.Capacity;
        _pollTimeout = options.Value.PollTimeout;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_capacity);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_pollTimeout, TimeSpan.Zero);

        _events = new Queue<HostEvent>(_capacity);
        _timeProvider = timeProvider;
        _applicationStopping = lifetime.ApplicationStopping;
    }

    /// <summary>
    /// Appends the event that <paramref name="createEvent"/> creates for the next event number and completes
    /// any waiting reads. If the buffer is full, the oldest event is discarded.
    /// </summary>
    public void Append(Func<int, HostEvent> createEvent)
    {
        TaskCompletionSource appended;
        lock (_lock)
        {
            _lastNumber++;
            if (_events.Count == _capacity)
            {
                _events.Dequeue();
            }

            _events.Enqueue(createEvent(_lastNumber));

            appended = _appended;
            _appended = CreateSignal();
        }

        appended.SetResult();
    }

    /// <summary>
    /// Returns the events whose number is greater than <paramref name="after"/>, which is the number of the last
    /// event the caller has read. Pass 0 to get every event that is still in the buffer.
    /// </summary>
    /// <remarks>
    /// If there are no such events, the read waits for the next one. It returns an empty batch if
    /// <see cref="HostEventBufferOptions.PollTimeout"/> elapses or the host starts shutting down.
    /// </remarks>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> was canceled.
    /// </exception>
    public async Task<EventBatch> ReadAsync(int after, CancellationToken cancellationToken)
    {
        Task appended;
        lock (_lock)
        {
            // Wait only if the caller has read every event. A number greater than the last one wasn't issued by
            // this process, so return immediately and let Next tell the caller where to resume.
            if (after != _lastNumber || _applicationStopping.IsCancellationRequested)
            {
                return GetBatch(after);
            }

            appended = _appended.Task;
        }

        // Stop waiting when the host starts shutting down. Kestrel waits for in-flight requests to complete, so a
        // pending read would delay shutdown.
        using var waitEnded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _applicationStopping);
        try
        {
            await appended.WaitAsync(_pollTimeout, _timeProvider, waitEnded.Token).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }

        lock (_lock)
        {
            return GetBatch(after);
        }
    }

    private EventBatch GetBatch(int after)
    {
        return new EventBatch
        {
            Events = [.. _events.Where(hostEvent => hostEvent.Number > after)],
            Next = _lastNumber,
        };
    }

    private static TaskCompletionSource CreateSignal()
    {
        // Run continuations asynchronously so that waiting reads don't resume inline on the publishing thread.
        return new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
