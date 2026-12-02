using System.Text.Json;

namespace Bravo.Core.Settings;

/// <summary>
/// The user settings.
/// </summary>
/// <remarks>
/// An instance is immutable: a change creates a new instance, which replaces the current one through
/// <see cref="IUserSettingsStore.ReplaceAsync"/>.
/// </remarks>
public sealed record UserSettings
{
    /// <summary>
    /// The default value of every setting.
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
    /// Options that only the web UI reads.
    /// </summary>
    /// <remarks>
    /// The host stores and returns this JSON value unchanged.
    /// </remarks>
    public JsonElement? CustomOptions { get; init; }
}
