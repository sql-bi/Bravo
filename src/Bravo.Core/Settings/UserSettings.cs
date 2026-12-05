using System.Text.Json;

namespace Bravo.Core.Settings;

/// <summary>
/// The user settings.
/// </summary>
/// <remarks>
/// An instance is immutable. To change a setting, create a copy with the new value and pass it to
/// <see cref="IUserSettingsStore.SaveAsync"/>. The settings never contain an administrator policy. See
/// <see cref="Policies.ApplicationPolicies"/>.
/// </remarks>
public sealed record UserSettings
{
    /// <summary>
    /// Gets the default settings.
    /// </summary>
    public static UserSettings Default { get; } = new();

    public Theme Theme { get; init; } = Theme.Auto;

    public bool TelemetryEnabled { get; init; } = true;

    public bool CustomTemplatesEnabled { get; init; } = true;

    public bool UpdateCheckEnabled { get; init; } = true;

    public bool UseSystemBrowserForAuthentication { get; init; }

    public DiagnosticLevel DiagnosticLevel { get; init; } = DiagnosticLevel.None;

    public ProxySettings Proxy { get; init; } = new();

    /// <summary>
    /// Gets the options that only the web UI reads. The host stores this JSON value and returns it unchanged.
    /// </summary>
    public JsonElement? CustomOptions { get; init; }
}
