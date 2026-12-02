using System;
using System.Collections.Generic;
using Bravo.Core.Telemetry;
using Bravo.Core.Updates;

namespace Bravo.Desktop.Telemetry;

// The names and the values are those of 1.0.x, because the queries on the Application Insights resource read the
// items of all versions together: do not rename a property or change the format of a value, and give a new
// property the name that 1.0.x uses if 1.0.x has it.
/// <summary>
/// The context values and the custom properties that every telemetry item of a run carries.
/// </summary>
internal sealed record TelemetryContext
{
    /// <summary>
    /// The anonymous user ID: the hash of the computer name and the user name
    /// (<see cref="TelemetryIdentity.UserId"/>).
    /// </summary>
    public required string UserId { get; init; }

    public required string SessionId { get; init; }

    /// <summary>
    /// The hash of the computer name (<see cref="TelemetryIdentity.RoleInstance"/>), sent in place of the host
    /// name that the SDK would send.
    /// </summary>
    public required string RoleInstance { get; init; }

    public required string OperatingSystem { get; init; }

    /// <summary>
    /// The semantic version of the build.
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// The custom properties of every item, by name.
    /// </summary>
    public required IReadOnlyDictionary<string, string> Properties { get; init; }

    /// <summary>
    /// Creates the context of the current user on this computer.
    /// </summary>
    /// <remarks>
    /// <paramref name="webViewVersion"/> is the version of the WebView2 runtime, or <see langword="null"/> when no
    /// runtime is installed.
    /// </remarks>
    public static TelemetryContext Create(
        BuildIdentity identity,
        TelemetrySession session,
        Installation installation,
        string? webViewVersion)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(session);

        return new TelemetryContext
        {
            UserId = TelemetryIdentity.UserId(Environment.MachineName, Environment.UserName),
            SessionId = session.Id,
            RoleInstance = TelemetryIdentity.RoleInstance(Environment.MachineName),
            OperatingSystem = Environment.OSVersion.ToString(),
            Version = identity.Version,
            Properties = new Dictionary<string, string>
            {
                ["ProductName"] = Product.ShortName,
                ["Version"] = identity.Version,
                ["Build"] = identity.FileVersion.ToString(),
                ["PublishMode"] = GetPublishMode(identity),
                ["InstallScope"] = GetInstallScope(installation),
                ["WebView2Version"] = webViewVersion ?? string.Empty,
            },
        };
    }

    /// <summary>
    /// Returns what the web UI needs for its own telemetry: the user ID, the session ID, the version and the
    /// properties of the host, with <paramref name="connectionString"/>, which is <see langword="null"/> for a
    /// build that sends no telemetry.
    /// </summary>
    public PageTelemetry ForPage(string? connectionString)
    {
        return new PageTelemetry
        {
            ConnectionString = connectionString,
            UserId = UserId,
            SessionId = SessionId,
            Version = Version,
            Properties = Properties,
        };
    }

    /// <summary>
    /// Returns the publish mode of the build, with the values that 1.0.x sends.
    /// </summary>
    /// <remarks>
    /// A development build sends <c>None</c>, the 1.0.x value for a build published in neither mode.
    /// </remarks>
    private static string GetPublishMode(BuildIdentity identity)
    {
        if (identity.IsDevelopmentBuild)
        {
            return "None";
        }

        return identity.IncludesRuntime ? "SelfContained" : "FrameworkDependent";
    }

    /// <summary>
    /// Returns the installation scope of the copy, with the values that 1.0.x sends.
    /// </summary>
    /// <remarks>
    /// <c>Portable</c> is a copy that no installer package installed.
    /// </remarks>
    private static string GetInstallScope(Installation installation)
    {
        return installation switch
        {
            Installation.PerMachine => "PerMachine",
            Installation.PerUser => "PerUser",
            _ => "Portable",
        };
    }
}
