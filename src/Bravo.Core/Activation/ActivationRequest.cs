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

    public int? ParentProcessId { get; init; }

    /// <summary>
    /// The parse errors of the command line. A request with errors is delivered like any other.
    /// </summary>
    public ImmutableArray<string> CommandLineErrors { get; init; } = [];
}
