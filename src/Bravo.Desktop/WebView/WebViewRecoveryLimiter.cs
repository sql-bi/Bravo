using System;
using System.Collections.Generic;

namespace Bravo.Desktop.WebView;

// The class references no WebView2 type, so its tests don't need the WebView2 Runtime.
/// <summary>
/// Limits how many times the <see cref="WebViewManager"/> recovers from a WebView2 process failure within a
/// time window. Without a limit, a web UI that fails on every load would be reloaded forever.
/// </summary>
/// <remarks>
/// This class isn't thread-safe. The manager calls it on the UI thread.
/// </remarks>
internal sealed class WebViewRecoveryLimiter(TimeProvider timeProvider)
{
    // The maximum number of recovery attempts within the window. The next process failure ends the application.
    private const int MaxAttempts = 3;

    // The time window in which the recovery attempts are counted. It's long enough for a web UI that fails on
    // every load to reach the limit on a slow computer.
    private static readonly TimeSpan s_window = TimeSpan.FromMinutes(5);

    private readonly TimeProvider _timeProvider = timeProvider;

    // The recovery attempt timestamps in the current window, oldest first.
    private readonly Queue<long> _attempts = new();

    /// <summary>
    /// Attempts to acquire a recovery attempt.
    /// </summary>
    /// <returns>
    /// <see langword="true"/> if fewer than three attempts were acquired within the last five minutes. The
    /// attempt is then counted.
    /// </returns>
    public bool TryAcquire()
    {
        var now = _timeProvider.GetTimestamp();
        while (_attempts.Count > 0 && _timeProvider.GetElapsedTime(_attempts.Peek(), now) > s_window)
        {
            _ = _attempts.Dequeue();
        }

        if (_attempts.Count >= MaxAttempts)
        {
            return false;
        }

        _attempts.Enqueue(now);

        return true;
    }
}
