using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Host.Features.FormatDax;

/// <summary>
/// Holds the updates that are running, so that the page can cancel one with another request. If the page aborted the
/// update's own request, it couldn't find out whether the engine had already accepted the changes.
/// </summary>
internal sealed class MeasureUpdates
{
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _cancellations = new();

    /// <summary>
    /// Cancels an update. The request can arrive before the update itself, which is then canceled as soon as it starts.
    /// It can also arrive too late, and then it leaves behind an entry that nobody uses.
    /// </summary>
    public Task CancelAsync(Guid id)
    {
        return GetCancellation(id).CancelAsync();
    }

    public async Task<T> RunAsync<T>(
        Guid id,
        Func<CancellationToken, Task<T>> update,
        CancellationToken cancellationToken)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(
            GetCancellation(id).Token,
            cancellationToken);
        try
        {
            return await update(cancellation.Token);
        }
        finally
        {
            _cancellations.TryRemove(id, out _);
        }
    }

    private CancellationTokenSource GetCancellation(Guid id)
    {
        return _cancellations.GetOrAdd(id, _ => new CancellationTokenSource());
    }
}
