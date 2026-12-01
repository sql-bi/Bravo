using System.Collections.Generic;

namespace Bravo.Api.Events;

/// <summary>
/// The response to a request for the host events that follow a given event number.
/// </summary>
public sealed record EventBatch
{
    /// <summary>
    /// The events with a number greater than the requested one, oldest first. Empty if the host published no such
    /// event before the long-polling timeout or before it began to stop. If the number of the first event is not
    /// the requested number plus one, the host no longer holds the events in between.
    /// </summary>
    public required IReadOnlyList<HostEvent> Events { get; init; }

    /// <summary>
    /// The number to pass in the next request: the number of the last event that the host has published.
    /// </summary>
    public required int Next { get; init; }
}
