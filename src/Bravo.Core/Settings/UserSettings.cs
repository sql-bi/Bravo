using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;
using Bravo.Core.Policies;

namespace Bravo.Core.Settings;

/// <summary>
/// The user's settings. Don't change the property names or the enum values: the settings file contains them, and users
/// who upgrade from Bravo 1.x already have one.
/// </summary>
internal sealed record UserSettings
{
    /// <summary>
    /// The settings to use if the user hasn't saved any, or if a saved value can't be read.
    /// </summary>
    public static UserSettings Default { get; } = new();

    /// <summary>
    /// The user's choice, or <see langword="null"/> if they haven't made one. <see cref="Telemetry.TelemetryConsent"/>
    /// decides whether Bravo can send telemetry.
    /// </summary>
    public bool? TelemetryEnabled { get; init; }

    public DiagnosticLevel DiagnosticLevel { get; init; }

    /// <summary>
    /// The user's choice. <see cref="ApplicationPolicies.UpdateCheckEnabled"/> can override it.
    /// </summary>
    public bool UpdateCheckEnabled { get; init; } = true;

    public Theme Theme { get; init; }

    // Bravo 1.x wrote null until the user changed the proxy. If any part of the proxy is invalid, all of it gets the
    // default: mixing saved and default values could route traffic in a way the user never chose.
    [AllowNull]
    public ProxySettings Proxy { get; init => field = value ?? new(); } = new();

    /// <summary>
    /// The user's choice. <see cref="ApplicationPolicies.UseSystemBrowserForAuthentication"/> can override it.
    /// </summary>
    public bool UseSystemBrowserForAuthentication { get; init; }

    /// <summary>
    /// The user's choice. <see cref="ApplicationPolicies.CustomTemplatesEnabled"/> can override it.
    /// </summary>
    public bool CustomTemplatesEnabled { get; init; } = true;

    /// <summary>
    /// The web UI's own options, such as the language. Bravo stores them as is.
    /// </summary>
    public JsonObject? CustomOptions { get; init; }
}
