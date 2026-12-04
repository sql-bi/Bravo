namespace Bravo.Api.Events;

// To add a kind of event, add a member to HostEventKind, a nullable property here if the event carries data,
// and a method to IHostEventPublisher. Then handle the new kind in the web UI.
/// <summary>
/// An event that occurred in the host and that the web UI needs to know about. All kinds of events use this type.
/// The <c>kind</c> member identifies the kind of event, and a kind that carries data has a member named after it,
/// such as <c>activation</c>.
/// </summary>
public sealed record HostEvent
{
    /// <summary>
    /// The sequence number of the event. The host numbers events in the order in which it publishes them,
    /// starting at 1 in each process, without gaps.
    /// </summary>
    public required int Number { get; init; }

    /// <summary>
    /// The kind of event.
    /// </summary>
    public required HostEventKind Kind { get; init; }

    /// <summary>
    /// The data of an <c>Activation</c> event. Present only when <c>kind</c> is <c>Activation</c>.
    /// </summary>
    public ActivationEvent? Activation { get; init; }
}
