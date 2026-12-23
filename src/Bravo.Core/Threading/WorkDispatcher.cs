using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;

namespace Bravo.Core.Threading;

/// <summary>
/// Runs one piece of work at a time for each key. A caller that asks for a key whose work is still running shares its
/// result.
/// </summary>
internal sealed class WorkDispatcher<TKey, TResult>
    where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, Lazy<Task<TResult>>> _workers = new();

    public Task<TResult> ScheduleAsync(TKey key, Func<TKey, Task<TResult>> work)
    {
        // Two callers can both create a worker, but only the one that ends up in the dictionary starts.
        var worker = _workers.GetOrAdd(key, _ => new Lazy<Task<TResult>>(() => RunAsync(key, work)));

        return worker.Value;
    }

    private async Task<TResult> RunAsync(TKey key, Func<TKey, Task<TResult>> work)
    {
        try
        {
            return await work(key);
        }
        finally
        {
            _workers.TryRemove(key, out _);
        }
    }
}
