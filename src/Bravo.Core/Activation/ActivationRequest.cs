using System.Collections.Immutable;

namespace Bravo.Core.Activation;

/// <summary>
/// What one start of the application asks for, parsed from its command line. Every start produces one request:
/// the start of the process that becomes the single-instance owner, and each later start, whose process hands
/// its request over to the owner.
/// </summary>
public sealed class ActivationRequest
{
    // The property names are part of the hand-over protocol: ActivationPayload serializes this class as JSON for
    // the single-instance owner, which can be another version of the application.

    /// <summary>
    /// A start with no arguments.
    /// </summary>
    public static ActivationRequest Empty { get; } = new();

    public string? ServerName { get; init; }

    public string? DatabaseName { get; init; }

    // The value of --ppid. Nothing reads it: the web UI finds the report of an activation by ServerName
    // (HostEvents.openReport in web/controllers/host-events.ts), where 1.0.x took it from this process. It stays
    // because --ppid is an option that a caller may still pass, and because a member of the hand-over payload
    // is never removed.
    public int? ParentProcessId { get; init; }

    /// <summary>
    /// The parse errors of the command line. A request with errors is delivered like any other.
    /// </summary>
    public ImmutableArray<string> CommandLineErrors { get; init; } = [];
}
