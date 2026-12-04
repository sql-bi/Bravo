using System.Collections.Immutable;

namespace Bravo.Core.Activation;

// An instance serializes this class to JSON when it redirects its activation to the running instance, which
// might be a different version of the application. For this reason, never rename or remove a property.
/// <summary>
/// Contains the application's activation arguments, parsed from the command line.
/// </summary>
public sealed class AppActivationArguments
{
    /// <summary>
    /// Gets the arguments that represent an empty command line.
    /// </summary>
    public static AppActivationArguments Empty { get; } = new();

    /// <summary>
    /// Gets the report's Analysis Services instance, such as <c>localhost:12345</c>, as specified by
    /// <c>--server</c>.
    /// </summary>
    public string? ServerName { get; init; }

    /// <summary>
    /// Gets the database name, as specified by <c>--database</c>.
    /// </summary>
    public string? DatabaseName { get; init; }

    /// <summary>
    /// Gets the value of <c>--ppid</c>. The value isn't used. The option exists only for callers that still
    /// pass it.
    /// </summary>
    public int? ParentProcessId { get; init; }

    /// <summary>
    /// Gets the command-line parse errors, as English sentences. The application is activated even when there
    /// are errors.
    /// </summary>
    public ImmutableArray<string> CommandLineErrors { get; init; } = [];
}
