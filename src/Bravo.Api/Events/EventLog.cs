using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;

namespace Bravo.Api.Events;

/// <summary>
/// Holds the most recent host events in memory, numbered from 1 in the order they were published, and implements
/// the long polling of <c>GET /events</c>: a read with nothing new to return waits for the next event.
/// </summary>
internal sealed class EventLog
{
    private readonly Lock _gate = new();
    private readonly Queue<HostEvent> _events;
    private readonly int _capacity;
    private readonly TimeSpan _waitLimit;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationToken _hostStopping;
    private TaskCompletionSource _appended = CreateSignal();
    private int _lastNumber;

    public EventLog(EventLogOptions options, TimeProvider timeProvider, IHostApplicationLifetime lifetime)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Capacity);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.WaitLimit, TimeSpan.Zero);

        _events = new Queue<HostEvent>(options.Capacity);
        _capacity = options.Capacity;
        _waitLimit = options.WaitLimit;
        _timeProvider = timeProvider;
        _hostStopping = lifetime.ApplicationStopping;
    }

    /// <summary>
    /// Appends the event that <paramref name="create"/> builds from the next event number, and completes the reads
    /// that are waiting.
    /// </summary>
    /// <remarks>
    /// When the log is full, the oldest event is dropped.
    /// </remarks>
    public void Append(Func<int, HostEvent> create)
    {
        TaskCompletionSource appended;
        lock (_gate)
        {
            _lastNumber++;
            if (_events.Count == _capacity)
            {
                _events.Dequeue();
            }

            _events.Enqueue(create(_lastNumber));

            appended = _appended;
            _appended = CreateSignal();
        }

        appended.SetResult();
    }

    /// <summary>
    /// Returns the events with a number greater than <paramref name="after"/>, the number of the last event that
    /// the caller has read.
    /// </summary>
    /// <remarks>
    /// Pass 0 to get all the events still held. If there is no such event, waits for the next one, and returns an
    /// empty batch when <see cref="EventLogOptions.WaitLimit"/> elapses or the host begins to stop.
    /// </remarks>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> was canceled.
    /// </exception>
    public async Task<EventBatch> ReadAsync(int after, CancellationToken cancellationToken)
    {
        Task appended;
        lock (_gate)
        {
            // Only a caller that has read every event waits. A number greater than the last one was not issued
            // by this process: the read returns at once, and Next gives the caller the number to continue from.
            if (after != _lastNumber || _hostStopping.IsCancellationRequested)
            {
                return TakeAfter(after);
            }

            appended = _appended.Task;
        }

        // The wait also ends when the host begins to stop. Kestrel waits for the requests in progress when it stops,
        // so a waiting long-polling request would otherwise delay the stop.
        using var waitEnded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _hostStopping);
        try
        {
            await appended.WaitAsync(_waitLimit, _timeProvider, waitEnded.Token).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }

        lock (_gate)
        {
            return TakeAfter(after);
        }
    }

    private EventBatch TakeAfter(int after)
    {
        return new EventBatch
        {
            Events = [.. _events.Where(hostEvent => hostEvent.Number > after)],
            Next = _lastNumber,
        };
    }

    private static TaskCompletionSource CreateSignal()
    {
        // RunContinuationsAsynchronously: the waiting reads resume on the thread pool, not inside Append on the
        // thread of the publisher.
        return new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
