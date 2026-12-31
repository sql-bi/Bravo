using System.CommandLine;
using System.Linq;

namespace Bravo.Core.Startup;

/// <summary>
/// Represents Bravo's command-line arguments. When the user starts Bravo from the External Tools ribbon, Power BI
/// Desktop passes the location of the report's model.
/// </summary>
/// <param name="Server">
/// The server that hosts the model: a Power BI Desktop engine or, for a report with a live connection, a remote server.
/// This is untrusted input, so validate it before connecting.
/// </param>
/// <param name="Database">
/// The name of the database that contains the model. For a semantic model in the Power BI service, it can be the ID
/// instead.
/// </param>
/// <param name="Error">
/// The error that describes the invalid arguments, if any. The valid ones keep their values.
/// </param>
internal sealed record CommandLineArguments(string? Server, string? Database, Error? Error = null)
{
    // These options must support the same syntax as in Bravo 1.x.
    private static readonly Option<string> s_serverOption = new("--server", "-s") { Required = true };
    private static readonly Option<string> s_databaseOption = new("--database", "-d") { Required = true };
    // A RootCommand would add options such as --help, but Bravo has no console to print to.
    private static readonly Command s_command = new("Bravo") { s_serverOption, s_databaseOption };
    private static readonly ParserConfiguration s_parserConfiguration = new()
    {
        // By default, the parser replaces an argument such as @file with the contents of that file.
        ResponseFileTokenReplacer = null,
    };

    public static CommandLineArguments None { get; } = new(Server: null, Database: null);

    /// <summary>
    /// Gets the original arguments. If another Bravo is open, it receives these and parses them itself.
    /// </summary>
    public string[] Args { get; init; } = [];

    public static CommandLineArguments Parse(string[] args)
    {
        // If there are no arguments, the user started Bravo directly, so the missing options aren't an error.
        if (args.Length == 0)
        {
            return None;
        }

        var result = s_command.Parse(args, s_parserConfiguration);
        var error = result.Errors.Count > 0
            ? StartupErrors.InvalidArguments(result.Errors.Select(error => error.Message))
            : null;

        var server = GetValidValue(result, s_serverOption);
        var database = GetValidValue(result, s_databaseOption);

        return new CommandLineArguments(server, database, error)
        {
            Args = args,
        };
    }

    /// <summary>
    /// Returns the value of an option, or <see langword="null"/> if the option is missing or invalid.
    /// </summary>
    private static string? GetValidValue(ParseResult result, Option<string> option)
    {
        // GetValue throws an exception if the option is invalid.
        var isInvalid = result.GetResult(option)?.Errors.Any() is true;

        return isInvalid ? null : result.GetValue(option);
    }
}
