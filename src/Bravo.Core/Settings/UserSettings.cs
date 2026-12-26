using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;
using Bravo.Core.Policies;

namespace Bravo.Core.Settings;

/// <summary>
/// Represents the user's settings. Don't change the property names or the enum values, because the settings files of
/// Bravo 1.x already contain them.
/// </summary>
internal sealed record UserSettings
{
    public static UserSettings Default { get; } = new();

    /// <summary>
    /// Gets the user's choice about telemetry, or <see langword="null"/> if they haven't made one.
    /// <see cref="Telemetry.TelemetryConsent"/> decides whether Bravo can send it.
    /// </summary>
    public bool? TelemetryEnabled { get; init; }

    public DiagnosticLevel DiagnosticLevel { get; init; }

    /// <summary>
    /// Gets a value indicating whether Bravo checks for updates automatically.
    /// <see cref="ApplicationPolicies.UpdateCheckEnabled"/> can override this setting.
    /// </summary>
    public bool UpdateCheckEnabled { get; init; } = true;

    public Theme Theme { get; init; }

    // Bravo 1.x wrote null until the user changed the proxy. If any part of the proxy is invalid, all of it gets the
    // default: mixing saved and default values could route traffic in a way the user never chose.
    [AllowNull]
    public ProxySettings Proxy { get; init => field = value ?? new(); } = new();

    /// <summary>
    /// Gets a value indicating whether the user signs in with the system browser.
    /// <see cref="ApplicationPolicies.UseSystemBrowserForAuthentication"/> can override this setting.
    /// </summary>
    public bool UseSystemBrowserForAuthentication { get; init; }

    /// <summary>
    /// Gets a value indicating whether the user can use custom date templates.
    /// <see cref="ApplicationPolicies.CustomTemplatesEnabled"/> can override this setting.
    /// </summary>
    public bool CustomTemplatesEnabled { get; init; } = true;

    /// <summary>
    /// Gets the web UI's own options, such as the language. Bravo stores them as they are.
    /// </summary>
    public JsonObject? CustomOptions { get; init; }
}
