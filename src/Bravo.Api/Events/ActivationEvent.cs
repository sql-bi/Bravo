using System.Collections.Generic;
using Bravo.Core.Activation;

namespace Bravo.Api.Events;

/// <summary>
/// The data of an <c>Activation</c> event, which contains the options parsed from the command line that started
/// the application.
/// </summary>
public sealed record ActivationEvent
{
    /// <summary>
    /// The value of the <c>--server</c> command-line option, such as <c>localhost:12345</c>. Omitted if the
    /// option wasn't specified.
    /// </summary>
    public string? ServerName { get; init; }

    /// <summary>
    /// The value of the <c>--database</c> command-line option. Omitted if the option wasn't specified.
    /// </summary>
    public string? DatabaseName { get; init; }

    /// <summary>
    /// The command-line parse errors, as English sentences. Empty if the command line is valid.
    /// </summary>
    public required IReadOnlyList<string> Errors { get; init; }

    internal static ActivationEvent FromArguments(AppActivationArguments arguments)
    {
        return new ActivationEvent
        {
            ServerName = arguments.ServerName,
            DatabaseName = arguments.DatabaseName,
            Errors = arguments.CommandLineErrors,
        };
    }
}
