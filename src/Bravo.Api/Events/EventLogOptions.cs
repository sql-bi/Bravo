using System;

namespace Bravo.Api.Events;

internal sealed record EventLogOptions
{
    /// <summary>
    /// The number of events that the log holds for a web UI that has not read them yet.
    /// </summary>
    /// <remarks>
    /// Events are rare: the default is meant to exceed the number that the web UI misses while it loads.
    /// </remarks>
    public int Capacity { get; init; } = 64;

    /// <summary>
    /// The long-polling timeout: how long a read waits for an event before it returns an empty batch.
    /// </summary>
    public TimeSpan WaitLimit { get; init; } = TimeSpan.FromSeconds(30);
}
