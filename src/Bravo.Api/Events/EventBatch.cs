using System.Collections.Generic;

namespace Bravo.Api.Events;

/// <summary>
/// The response to a request for the host events that follow a specified event number.
/// </summary>
public sealed record EventBatch
{
    /// <summary>
    /// The events whose number is greater than the requested number, oldest first. The list is empty if the host
    /// published no such event before the long-polling timeout elapsed or before the host started shutting down.
    /// If the number of the first event isn't the requested number plus one, the host no longer has the events in
    /// between.
    /// </summary>
    public required IReadOnlyList<HostEvent> Events { get; init; }

    /// <summary>
    /// The number to pass in the next request, which is the number of the last event the host has published.
    /// </summary>
    public required int Next { get; init; }
}
