using System;
using System.Threading;

namespace Bravo.Platform.Windows.SingleInstance;

/// <summary>
/// The ownership of the single instance: a named mutex that one process at a time holds, from
/// <see cref="TryAcquire"/> until <see cref="Dispose"/> or until the process ends.
/// </summary>
/// <remarks>
/// A mutex is owned by a thread: call <see cref="Dispose"/> on the thread that called <see cref="TryAcquire"/>.
/// </remarks>
public sealed class InstanceOwnership : IDisposable
{
    private readonly Mutex _mutex;
    private bool _disposed;

    private InstanceOwnership(InstanceNames names, Mutex mutex)
    {
        Names = names;
        _mutex = mutex;
    }

    public InstanceNames Names { get; }

    /// <summary>
    /// Acquires the ownership, waiting up to <paramref name="wait"/> for the current owner to release it.
    /// </summary>
    /// <returns><see langword="null"/> when another process still holds the ownership.</returns>
    /// <exception cref="UnauthorizedAccessException">The mutex exists and denies access to this process.</exception>
    /// <exception cref="WaitHandleCannotBeOpenedException">The mutex exists and does not belong to the current user.</exception>
    public static InstanceOwnership? TryAcquire(InstanceNames names, TimeSpan wait)
    {
        ArgumentNullException.ThrowIfNull(names);

        // One instance per user and per Windows session: a user with two sessions on the same computer, as on a
        // Remote Desktop server, runs one instance in each.
        var options = new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = true };
        var mutex = new Mutex(initiallyOwned: false, names.MutexName, options);
        try
        {
            if (!mutex.WaitOne(wait))
            {
                mutex.Dispose();
                return null;
            }
        }
        catch (AbandonedMutexException)
        {
            // The previous owner ended without releasing the mutex, for example in a crash. WaitOne has still
            // acquired the mutex for this thread, so this process is the owner.
        }
        catch
        {
            mutex.Dispose();
            throw;
        }

        return new InstanceOwnership(names, mutex);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
