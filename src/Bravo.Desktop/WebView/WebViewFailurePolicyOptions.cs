using System;

namespace Bravo.Desktop.WebView;

/// <summary>
/// The recovery limit of <see cref="WebViewFailurePolicy"/>.
/// </summary>
internal sealed record WebViewFailurePolicyOptions
{
    /// <summary>
    /// The number of recoveries, reloads and recreations together, allowed within <see cref="Period"/>.
    /// </summary>
    public int MaxRecoveries { get; init; } = 3;

    /// <summary>
    /// The sliding window in which recoveries are counted.
    /// </summary>
    /// <remarks>
    /// It is long enough for a web UI that crashes at every load to reach <see cref="MaxRecoveries"/> on a slow
    /// computer.
    /// </remarks>
    public TimeSpan Period { get; init; } = TimeSpan.FromMinutes(5);
}
