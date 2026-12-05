using System;
using System.Collections.Generic;
using Bravo.Core.Hosting;

namespace Bravo.Core.Telemetry;

/// <summary>
/// Provides the values that all telemetry items in a run have in common.
/// </summary>
/// <remarks>
/// Queries on the Application Insights resource read items from every released version together. Don't
/// rename a property or change a value format.
/// </remarks>
public sealed record TelemetryCommonProperties
{
    /// <summary>
    /// Gets the anonymous user ID, which is a hash computed from the computer name and the user name.
    /// </summary>
    public required string UserId { get; init; }

    /// <summary>
    /// Gets the <see cref="TelemetrySession"/> ID.
    /// </summary>
    public required string SessionId { get; init; }

    /// <summary>
    /// Gets the computer name hash, which is sent instead of the host name.
    /// </summary>
    public required string RoleInstance { get; init; }

    /// <summary>
    /// Gets the Windows version, as <see cref="Environment.OSVersion"/> formats it.
    /// </summary>
    public required string OperatingSystem { get; init; }

    /// <summary>
    /// Gets the application's semantic version.
    /// </summary>
    public required string ApplicationVersion { get; init; }

    /// <summary>
    /// Gets the custom properties that every telemetry item has, by name.
    /// </summary>
    public required IReadOnlyDictionary<string, string> Properties { get; init; }

    /// <summary>
    /// Creates the common properties for the current user on this computer.
    /// </summary>
    /// <param name="environment">The environment that the application is running in.</param>
    /// <param name="session">The telemetry session for this run.</param>
    /// <param name="installationContext">The context in which the application was installed.</param>
    /// <param name="webView2Version">
    /// The WebView2 Runtime version, or <see langword="null"/> if no runtime is installed.
    /// </param>
    public static TelemetryCommonProperties Create(
        BravoHostEnvironment environment,
        TelemetrySession session,
        InstallationContext installationContext,
        string? webView2Version)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(session);

        return new TelemetryCommonProperties
        {
            UserId = TelemetryIdentity.GetUserId(Environment.MachineName, Environment.UserName),
            SessionId = session.Id,
            RoleInstance = TelemetryIdentity.GetRoleInstance(Environment.MachineName),
            OperatingSystem = Environment.OSVersion.ToString(),
            ApplicationVersion = environment.ApplicationVersion,
            Properties = new Dictionary<string, string>
            {
                ["ProductName"] = BravoHostEnvironment.ApplicationName,
                ["Version"] = environment.ApplicationVersion,
                ["Build"] = environment.FileVersion.ToString(),
                ["PublishMode"] = GetPublishMode(environment),
                ["InstallScope"] = GetInstallScope(installationContext),
                ["WebView2Version"] = webView2Version ?? string.Empty,
            },
        };
    }

    // A development build is published in neither mode, so it sends "None".
    private static string GetPublishMode(BravoHostEnvironment environment)
    {
        if (environment.IsDevelopment())
        {
            return "None";
        }

        return environment.IsSelfContained ? "SelfContained" : "FrameworkDependent";
    }

    // "Portable" means that no MSI package installed this copy.
    private static string GetInstallScope(InstallationContext installationContext)
    {
        return installationContext switch
        {
            InstallationContext.PerMachine => "PerMachine",
            InstallationContext.PerUser => "PerUser",
            _ => "Portable",
        };
    }
}
