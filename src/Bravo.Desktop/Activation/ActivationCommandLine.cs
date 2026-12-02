using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Bravo.Core.Activation;
using Bravo.Desktop.Development;

namespace Bravo.Desktop.Activation;

/// <summary>
/// Parses the command line of the application into an <see cref="ActivationRequest"/> and, in a development
/// build, into the <c>--dev-*</c> options.
/// </summary>
internal static class ActivationCommandLine
{
    // The development options that CrashReporter.CreateArguments also passes to the crash reporter.
    internal const string DataFolderOptionName = "--dev-data-folder";
    internal const string PolicyKeyOptionName = "--dev-policy-key";
    internal const string TelemetryEndpointOptionName = "--dev-telemetry-endpoint";

    /// <summary>
    /// Parses <paramref name="args"/>, the command-line arguments without the program name.
    /// </summary>
    /// <remarks>
    /// An invalid argument never stops the start: each parse error is added to
    /// <see cref="ActivationRequest.CommandLineErrors"/>, and the request keeps the values that are valid. An empty
    /// command line is valid. The <c>--dev-*</c> options exist only when <paramref name="identity"/> is a
    /// development build: a release build reports them as unknown arguments.
    /// </remarks>
    public static StartArguments Parse(string[] args, BuildIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(identity);

        if (!identity.IsDevelopmentBuild)
        {
            return new StartArguments(ParseActivation(args, developmentErrors: []), DevelopmentOptions.None);
        }

        // The --dev-* options are parsed first. The unmatched tokens are then parsed as the command line of a
        // release build.
        var origin = new Option<string>("--dev-origin");
        var connectionFile = new Option<string>("--dev-connection-file");
        var updateFeed = new Option<string>("--dev-update-feed");
        var dataFolder = new Option<string>(DataFolderOptionName);
        var policyKey = new Option<string>(PolicyKeyOptionName);
        var telemetryEndpoint = new Option<string>(TelemetryEndpointOptionName);
        var crash = new Option<DevelopmentCrash>("--dev-crash");
        var command = new Command("Bravo")
        {
            origin, connectionFile, updateFeed, dataFolder, policyKey, telemetryEndpoint, crash,
        };
        command.TreatUnmatchedTokensAsErrors = false;
        var result = command.Parse(args, CreateConfiguration());

        var errors = result.Errors.Select(error => error.Message).ToList();
        var development = new DevelopmentOptions
        {
            AllowedOrigin = ReadOrigin(result, origin, errors),
            ConnectionFilePath = ReadPath(result, connectionFile, errors),
            UpdateFeedAddress = ReadAddress(result, updateFeed, errors),
            DataFolderPath = ReadPath(result, dataFolder, errors),
            PolicyKeyName = ReadKeyName(result, policyKey, errors),
            TelemetryEndpoint = ReadOrigin(result, telemetryEndpoint, errors),
            Crash = HasValue(result, crash) ? result.GetValue(crash) : null,
        };

        return new StartArguments(ParseActivation([.. result.UnmatchedTokens], errors), development);
    }

    private static ActivationRequest ParseActivation(string[] args, List<string> developmentErrors)
    {
        if (args.Length == 0 && developmentErrors.Count == 0)
        {
            return ActivationRequest.Empty;
        }

        if (args.Length == 0)
        {
            return new ActivationRequest { CommandLineErrors = [.. developmentErrors] };
        }

        // Public contract: --server (alias -s), --database (alias -d) and --ppid keep their names. Power BI Desktop
        // starts the application with the arguments of its external tool registration,
        // --server="%server%" --database="%database%" (ExternalToolRegistration in Bravo.Setup), and 1.0.x accepts
        // the same three options. ActivationCommandLineTests.Parse_ValuesAfterAnEqualsSign_ReturnsThem parses the
        // arguments in that form.
        var server = new Option<string>("--server", "-s") { Required = true };
        var database = new Option<string>("--database", "-d") { Required = true };
        var parentProcessId = new Option<int>("--ppid");

        // Command, not RootCommand: RootCommand also defines --help and --version, which this application reports
        // as unknown arguments.
        var command = new Command("Bravo") { server, database, parentProcessId };
        var result = command.Parse(args, CreateConfiguration());

        return new ActivationRequest
        {
            ServerName = HasValue(result, server) ? result.GetValue(server) : null,
            DatabaseName = HasValue(result, database) ? result.GetValue(database) : null,
            ParentProcessId = HasValue(result, parentProcessId) ? result.GetValue(parentProcessId) : null,
            CommandLineErrors = [.. developmentErrors, .. result.Errors.Select(error => error.Message)],
        };
    }

    private static ParserConfiguration CreateConfiguration()
    {
        // Response files are disabled: by default System.CommandLine replaces an argument that starts with @ with
        // the content of the file that it names. Parsing must not read the disk, because it runs before the
        // single-instance arbitration.
        return new ParserConfiguration { ResponseFileTokenReplacer = null };
    }

    // GetValue throws for an option with an error and returns the default of the type for a missing one.
    private static bool HasValue(ParseResult result, Option option)
    {
        var optionResult = result.GetResult(option);
        return optionResult is not null && !optionResult.Implicit && !optionResult.Errors.Any();
    }

    private static string? ReadOrigin(ParseResult result, Option<string> option, List<string> errors)
    {
        if (!HasValue(result, option))
        {
            return null;
        }

        // An origin is a scheme, a host and a port, as a browser writes it in the Origin header: the API compares
        // the two as text.
        var value = result.GetValue(option);
        var isOrigin = IsWebAddress(value, out var uri)
            && string.Equals(uri.GetLeftPart(UriPartial.Authority), value, StringComparison.OrdinalIgnoreCase);
        if (!isOrigin)
        {
            errors.Add($"The value of '{option.Name}' is not an origin, such as http://127.0.0.1:8098: '{value}'.");
            return null;
        }

        return uri!.GetLeftPart(UriPartial.Authority);
    }

    private static Uri? ReadAddress(ParseResult result, Option<string> option, List<string> errors)
    {
        if (!HasValue(result, option))
        {
            return null;
        }

        var value = result.GetValue(option);
        if (!IsWebAddress(value, out var address))
        {
            errors.Add($"The value of '{option.Name}' is not an address, such as http://127.0.0.1:8099/currentversion.json: '{value}'.");
            return null;
        }

        return address;
    }

    private static bool IsWebAddress(string? value, [NotNullWhen(true)] out Uri? address)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out address)
            && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);
    }

    private static string? ReadKeyName(ParseResult result, Option<string> option, List<string> errors)
    {
        if (!HasValue(result, option))
        {
            return null;
        }

        // A key name is a path relative to a registry hive, such as Software\Bravo.Tests\Policies: it is not empty,
        // and it starts neither with a backslash nor with the name of a hive, such as HKEY_CURRENT_USER or HKCU.
        var value = result.GetValue(option);
        var first = value?.Split('\\')[0];
        var isKeyName = !string.IsNullOrWhiteSpace(value)
            && first is { Length: > 0 }
            && !first.StartsWith("HKEY_", StringComparison.OrdinalIgnoreCase)
            && !first.Equals("HKCU", StringComparison.OrdinalIgnoreCase);
        if (!isKeyName)
        {
            errors.Add($"The value of '{option.Name}' is not a key under HKEY_CURRENT_USER, such as Software\\Bravo.Tests\\Policies: '{value}'.");
            return null;
        }

        return value;
    }

    private static string? ReadPath(ParseResult result, Option<string> option, List<string> errors)
    {
        if (!HasValue(result, option))
        {
            return null;
        }

        var value = result.GetValue(option);
        try
        {
            return Path.GetFullPath(value!);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            errors.Add($"The value of '{option.Name}' is not a path: '{value}'.");
            return null;
        }
    }
}
