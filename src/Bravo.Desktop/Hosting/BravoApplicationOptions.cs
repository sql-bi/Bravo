using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.CommandLine;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using Bravo.Core.Activation;
using Bravo.Desktop.Development;
using Microsoft.Extensions.Hosting;

namespace Bravo.Desktop.Hosting;

/// <summary>
/// Options for configuring <see cref="BravoApplication"/>. They come from the build and from the command line.
/// </summary>
/// <remarks>
/// The <c>--dev-*</c> options are available only in a development build. They let the web UI run in a browser
/// and let tests use their own data directory, policy key, update feed, and telemetry endpoint.
/// </remarks>
internal sealed class BravoApplicationOptions
{
    /// <summary>
    /// The assembly metadata key that marks a release build.
    /// </summary>
    /// <remarks>
    /// The project sets it to <c>true</c> only when the <c>BravoReleaseBuild</c> property is <c>true</c>. Any
    /// other build is a development build, including a Release configuration built on a developer machine.
    /// </remarks>
    internal const string ReleaseBuildMetadataName = "BravoReleaseBuild";

    // The abbreviations that reg.exe accepts for the predefined registry keys.
    // https://learn.microsoft.com/windows-server/administration/windows-commands/reg-query
    private static readonly ImmutableArray<string> s_hiveAbbreviations = ["HKLM", "HKCU", "HKCR", "HKU", "HKCC"];

    /// <summary>
    /// Gets the environment name, which is <see cref="Environments.Development"/> for a development build and
    /// <see cref="Environments.Production"/> for a release build.
    /// </summary>
    public string EnvironmentName { get; init; } = Environments.Production;

    /// <summary>
    /// Gets the activation arguments: the report to open, if any, and any command-line parse errors.
    /// </summary>
    public AppActivationArguments ActivationArguments { get; init; } = AppActivationArguments.Empty;

    /// <summary>
    /// Gets the directory in which the application stores user data, as specified by <c>--dev-data-folder</c>.
    /// </summary>
    public string? AppDataDirectory { get; init; }

    /// <summary>
    /// Gets an additional origin that the API's CORS policy allows, as specified by <c>--dev-origin</c>.
    /// This is typically the development server origin, such as <c>http://127.0.0.1:8098</c>.
    /// </summary>
    public string? AllowedOrigin { get; init; }

    /// <summary>
    /// Gets the path of the file to which <see cref="ConnectionFileWriter"/> writes the API address and token,
    /// as specified by <c>--dev-connection-file</c>.
    /// </summary>
    public string? ConnectionFilePath { get; init; }

    /// <summary>
    /// Gets the update feed URL, as specified by <c>--dev-update-feed</c>. A development build has no
    /// default update feed.
    /// </summary>
    public Uri? UpdateFeedAddress { get; init; }

    /// <summary>
    /// Gets the registry key under <c>HKEY_CURRENT_USER</c> from which the application reads its policies, as
    /// specified by <c>--dev-policy-key</c>. Without this option, a development build reads no policies.
    /// </summary>
    public string? PolicyKeyName { get; init; }

    /// <summary>
    /// Gets the origin of the telemetry ingestion endpoint, as specified by <c>--dev-telemetry-endpoint</c>.
    /// Without this option, a development build sends no telemetry.
    /// </summary>
    public string? TelemetryEndpoint { get; init; }

    /// <summary>
    /// Gets the location where the application throws an unhandled exception, as specified by
    /// <c>--dev-crash</c>.
    /// </summary>
    public DevelopmentCrash? Crash { get; init; }

    /// <summary>
    /// Gets the folder that contains the WebView2 Runtime to use in place of the installed one, as specified by
    /// <c>--dev-browser-executable-folder</c>.
    /// </summary>
    public string? BrowserExecutableFolder { get; init; }

    /// <summary>
    /// Parses the command-line arguments of the current process.
    /// </summary>
    public static BravoApplicationOptions Parse(string[] args)
    {
        return Parse(args, GetEnvironmentName(typeof(BravoApplicationOptions).Assembly));
    }

    /// <summary>
    /// Parses the specified command-line arguments, which don't include the program name.
    /// </summary>
    /// <remarks>
    /// Invalid arguments don't prevent the application from starting. Each parse error is added to
    /// <see cref="AppActivationArguments.CommandLineErrors"/>, and the valid values are still used. A release
    /// build reports the <c>--dev-*</c> options as unknown arguments.
    /// </remarks>
    internal static BravoApplicationOptions Parse(string[] args, string environmentName)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (!string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase))
        {
            return new BravoApplicationOptions
            {
                EnvironmentName = environmentName,
                ActivationArguments = ParseActivationArguments(args, developmentErrors: []),
            };
        }

        // Parse the --dev-* options first. The remaining tokens are then parsed the same way as in a release
        // build.
        var origin = new Option<string>("--dev-origin");
        var connectionFile = new Option<string>("--dev-connection-file");
        var updateFeed = new Option<string>("--dev-update-feed");
        var dataFolder = new Option<string>("--dev-data-folder");
        var policyKey = new Option<string>("--dev-policy-key");
        var telemetryEndpoint = new Option<string>("--dev-telemetry-endpoint");
        var crash = new Option<DevelopmentCrash>("--dev-crash");
        var browserExecutableFolder = new Option<string>("--dev-browser-executable-folder");
        var command = new Command("Bravo")
        {
            origin, connectionFile, updateFeed, dataFolder, policyKey, telemetryEndpoint, crash, browserExecutableFolder,
        };
        command.TreatUnmatchedTokensAsErrors = false;
        var result = command.Parse(args, CreateParserConfiguration());

        var errors = result.Errors.Select(error => error.Message).ToList();

        return new BravoApplicationOptions
        {
            EnvironmentName = environmentName,
            AllowedOrigin = GetOrigin(result, origin, errors),
            ConnectionFilePath = GetFullPath(result, connectionFile, errors),
            UpdateFeedAddress = GetWebAddress(result, updateFeed, errors),
            AppDataDirectory = GetFullPath(result, dataFolder, errors),
            PolicyKeyName = GetKeyName(result, policyKey, errors),
            TelemetryEndpoint = GetOrigin(result, telemetryEndpoint, errors),
            Crash = HasValue(result, crash) ? result.GetValue(crash) : null,
            BrowserExecutableFolder = GetFullPath(result, browserExecutableFolder, errors),
            ActivationArguments = ParseActivationArguments([.. result.UnmatchedTokens], errors),
        };
    }

    internal static string GetEnvironmentName(Assembly assembly)
    {
        var isReleaseBuild = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(metadata =>
            metadata.Key == ReleaseBuildMetadataName
            && string.Equals(metadata.Value, bool.TrueString, StringComparison.OrdinalIgnoreCase));

        return isReleaseBuild ? Environments.Production : Environments.Development;
    }

    private static AppActivationArguments ParseActivationArguments(string[] args, List<string> developmentErrors)
    {
        if (args.Length == 0)
        {
            return developmentErrors.Count == 0
                ? AppActivationArguments.Empty
                : new AppActivationArguments { CommandLineErrors = [.. developmentErrors] };
        }

        // Power BI Desktop starts an external tool with --server="%server%" --database="%database%", so the names
        // and aliases of these options must not change.
        var server = new Option<string>("--server", "-s") { Required = true };
        var database = new Option<string>("--database", "-d") { Required = true };
        var parentProcessId = new Option<int>("--ppid");

        // Use Command rather than RootCommand. RootCommand adds --help and --version, which this application
        // treats as unknown arguments.
        var command = new Command("Bravo") { server, database, parentProcessId };
        var result = command.Parse(args, CreateParserConfiguration());

        return new AppActivationArguments
        {
            ServerName = HasValue(result, server) ? result.GetValue(server) : null,
            DatabaseName = HasValue(result, database) ? result.GetValue(database) : null,
            ParentProcessId = HasValue(result, parentProcessId) ? result.GetValue(parentProcessId) : null,
            CommandLineErrors = [.. developmentErrors, .. result.Errors.Select(error => error.Message)],
        };
    }

    private static ParserConfiguration CreateParserConfiguration()
    {
        // Disable response files. By default, System.CommandLine replaces an argument that starts with @ with the
        // contents of the file it refers to, and parsing must not read from disk.
        return new ParserConfiguration { ResponseFileTokenReplacer = null };
    }

    // GetValue throws if the option has an error and returns the default value if the option is missing.
    private static bool HasValue(ParseResult result, Option option)
    {
        var optionResult = result.GetResult(option);
        return optionResult is not null && !optionResult.Implicit && !optionResult.Errors.Any();
    }

    private static string? GetOrigin(ParseResult result, Option<string> option, List<string> errors)
    {
        if (!HasValue(result, option))
        {
            return null;
        }

        // An origin consists of a scheme, a host, and a port, in the form that a browser sends in the Origin
        // header. The API compares origins as text.
        var value = result.GetValue(option);
        var isOrigin = TryCreateWebAddress(value, out var address)
            && string.Equals(address.GetLeftPart(UriPartial.Authority), value, StringComparison.OrdinalIgnoreCase);
        if (!isOrigin)
        {
            errors.Add($"'{value}' is not a valid origin for '{option.Name}'. Specify an origin such as http://127.0.0.1:8098.");
            return null;
        }

        return address!.GetLeftPart(UriPartial.Authority);
    }

    private static Uri? GetWebAddress(ParseResult result, Option<string> option, List<string> errors)
    {
        if (!HasValue(result, option))
        {
            return null;
        }

        var value = result.GetValue(option);
        if (!TryCreateWebAddress(value, out var address))
        {
            errors.Add($"'{value}' is not a valid HTTP or HTTPS address for '{option.Name}'.");
            return null;
        }

        return address;
    }

    private static bool TryCreateWebAddress(string? value, [NotNullWhen(true)] out Uri? address)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out address)
            && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);
    }

    private static string? GetKeyName(ParseResult result, Option<string> option, List<string> errors)
    {
        if (!HasValue(result, option))
        {
            return null;
        }

        // The key name is relative to a registry hive, so it must not start with a backslash or with a hive name
        // such as HKEY_CURRENT_USER or HKCU. The registry limits each key name in the path to 255 characters.
        // https://learn.microsoft.com/windows/win32/sysinfo/registry-element-size-limits
        var value = result.GetValue(option);
        var names = value?.Split('\\') ?? [];
        var isKeyName = !string.IsNullOrWhiteSpace(value)
            && names[0] is { Length: > 0 } first
            && !first.StartsWith("HKEY_", StringComparison.OrdinalIgnoreCase)
            && !s_hiveAbbreviations.Contains(first, StringComparer.OrdinalIgnoreCase)
            && names.All(name => name.Length <= 255);
        if (!isKeyName)
        {
            errors.Add($"'{value}' is not a valid key name for '{option.Name}'. Specify a path relative to HKEY_CURRENT_USER.");
            return null;
        }

        return value;
    }

    private static string? GetFullPath(ParseResult result, Option<string> option, List<string> errors)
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
            errors.Add($"'{value}' is not a valid path for '{option.Name}'.");
            return null;
        }
    }
}
