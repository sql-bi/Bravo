using System;

namespace Bravo.Api.Events;

internal sealed class HostEventBufferOptions
{
    /// <summary>
    /// Gets or sets the maximum number of events that the buffer keeps for a web UI that hasn't read them yet.
    /// </summary>
    /// <remarks>
    /// Events are infrequent. The default is larger than the number of events the web UI can miss while it loads.
    /// </remarks>
    public int Capacity { get; set; } = 64;

    /// <summary>
    /// Gets or sets the amount of time a read waits for an event before returning an empty batch.
    /// </summary>
    public TimeSpan PollTimeout { get; set; } = TimeSpan.FromSeconds(30);
}
