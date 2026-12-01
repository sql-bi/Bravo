using System.Collections.Generic;
using Bravo.Core.Activation;

namespace Bravo.Api.Events;

/// <summary>
/// The data of an <c>Activation</c> event: the options parsed from the command line of one start of the
/// application.
/// </summary>
public sealed record ActivationEvent
{
    /// <summary>
    /// The value of the <c>--server</c> command-line option, such as <c>localhost:12345</c>. Absent if the command
    /// line has no such option.
    /// </summary>
    public string? ServerName { get; init; }

    /// <summary>
    /// The value of the <c>--database</c> command-line option. Absent if the command line has no such option.
    /// </summary>
    public string? DatabaseName { get; init; }

    /// <summary>
    /// The parse errors of the command line, as sentences in English. Empty if the command line is valid.
    /// </summary>
    public required IReadOnlyList<string> Errors { get; init; }

    internal static ActivationEvent FromRequest(ActivationRequest request)
    {
        return new ActivationEvent
        {
            ServerName = request.ServerName,
            DatabaseName = request.DatabaseName,
            Errors = request.CommandLineErrors,
        };
    }
}
