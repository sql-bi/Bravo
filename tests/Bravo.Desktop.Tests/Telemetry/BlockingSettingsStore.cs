using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Settings;

namespace Bravo.Desktop.Tests.Telemetry;

/// <summary>
/// A settings store that can make one read of <see cref="Current"/> wait after it has taken the value, as a
/// thread that is preempted between reading the settings and using them does.
/// </summary>
internal sealed class BlockingSettingsStore(IUserSettingsStore inner) : IUserSettingsStore
{
    private readonly IUserSettingsStore _inner = inner;
    private readonly TaskCompletionSource _readStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _unblocked = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _blockNextRead;

    public event EventHandler? Changed
    {
        add => _inner.Changed += value;
        remove => _inner.Changed -= value;
    }

    /// <summary>
    /// Gets a task that completes when the blocked read has taken the value.
    /// </summary>
    public Task ReadStarted => _readStarted.Task;

    public UserSettings Current
    {
        get
        {
            var current = _inner.Current;
            if (Interlocked.Exchange(ref _blockNextRead, 0) == 1)
            {
                _readStarted.SetResult();
                _unblocked.Task.Wait(TimeSpan.FromSeconds(30));
            }

            return current;
        }
    }

    /// <summary>
    /// Makes the next read of <see cref="Current"/> wait until <see cref="Unblock"/> is called.
    /// </summary>
    public void BlockNextRead()
    {
        Interlocked.Exchange(ref _blockNextRead, 1);
    }

    public void Unblock()
    {
        _unblocked.SetResult();
    }

    public Task SaveAsync(UserSettings settings, CancellationToken cancellationToken)
    {
        return _inner.SaveAsync(settings, cancellationToken);
    }
}
