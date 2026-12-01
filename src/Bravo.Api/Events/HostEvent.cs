namespace Bravo.Api.Events;

// Public, like every type that the API sends or receives: validation and the OpenAPI descriptions are generated
// only for public types.
//
// To add a kind of event, add a member to HostEventKind, a nullable property here if the kind has data, and a
// method to IHostEventPublisher. The web UI handles the kind in HostEvents.dispatch
// (web/controllers/host-events.ts).
/// <summary>
/// A host event: something that happened in the host and that the web UI must know. Every kind of event has this
/// one type. <c>kind</c> names the kind, and a kind that has data has a member named after it, such as
/// <c>activation</c>.
/// </summary>
public sealed record HostEvent
{
    /// <summary>
    /// The sequence number of the event. The host numbers its events in the order it publishes them, starting at 1
    /// in each process and without gaps.
    /// </summary>
    public required int Number { get; init; }

    /// <summary>
    /// The kind of the event.
    /// </summary>
    public required HostEventKind Kind { get; init; }

    /// <summary>
    /// The data of an <c>Activation</c> event. Present only when <c>kind</c> is <c>Activation</c>.
    /// </summary>
    public ActivationEvent? Activation { get; init; }
}
