using System.CommandLine;
using System.Linq;
using Bravo.Core.Startup;

namespace Bravo;

/// <summary>
/// Parses the command line of Bravo.exe. The options must support the same syntax as in Bravo 1.x.
/// </summary>
internal static class CommandLineArguments
{
    private static readonly Option<string> s_server = new("--server", "-s") { Required = true };
    private static readonly Option<string> s_database = new("--database", "-d") { Required = true };
    // A RootCommand would add options such as --help, but Bravo has no console to print to.
    private static readonly Command s_command = new("Bravo") { s_server, s_database };

    public static StartupArguments Parse(string[] args)
    {
        // The options are required only if there are any arguments. Without them, the user started Bravo directly.
        if (args.Length == 0)
        {
            return StartupArguments.None;
        }

        var result = s_command.Parse(args);
        var error = result.Errors.Count > 0
            ? StartupErrors.InvalidArguments(result.Errors.Select(error => error.Message))
            : null;

        return new StartupArguments(GetValue(result, s_server), GetValue(result, s_database), error);
    }

    /// <summary>
    /// Returns the value of an option, or <see langword="null"/> if the option is missing or invalid.
    /// </summary>
    private static string? GetValue(ParseResult result, Option<string> option)
    {
        var optionResult = result.GetResult(option);

        // GetValueOrDefault throws an exception if the option is invalid.
        return optionResult is null || optionResult.Errors.Any() ? null : optionResult.GetValueOrDefault<string>();
    }
}
