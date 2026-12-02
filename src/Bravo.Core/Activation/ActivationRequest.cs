using System.Collections.Immutable;

namespace Bravo.Core.Activation;

// The property names are part of the hand-over protocol: ActivationPayload serializes this class as JSON for the
// single-instance owner, which can be another version of the application.
/// <summary>
/// What one start of the application asks for, parsed from its command line.
/// </summary>
/// <remarks>
/// Every start produces one request: the start of the process that becomes the single-instance owner, and each
/// later start, whose process hands its request over to the owner.
/// </remarks>
public sealed class ActivationRequest
{
    /// <summary>
    /// A start with no arguments.
    /// </summary>
    public static ActivationRequest Empty { get; } = new();

    public string? ServerName { get; init; }

    public string? DatabaseName { get; init; }

    // Nothing reads this property: the web UI finds the report of an activation by ServerName
    // (HostEvents.openReport in web/controllers/host-events.ts), where 1.0.x found it by this process ID. The
    // property stays because --ppid is an option that a caller may still pass, and because a member of the
    // hand-over payload is never removed.
    /// <summary>
    /// The value of the <c>--ppid</c> option.
    /// </summary>
    public int? ParentProcessId { get; init; }

    /// <summary>
    /// The parse errors of the command line.
    /// </summary>
    /// <remarks>
    /// A request with errors is delivered like any other.
    /// </remarks>
    public ImmutableArray<string> CommandLineErrors { get; init; } = [];
}
