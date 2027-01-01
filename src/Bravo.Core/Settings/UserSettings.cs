using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Bravo.Core.Policies;

namespace Bravo.Core.Settings;

/// <summary>
/// Represents the user's settings. Don't change the property names or the enum values, because the settings files of
/// Bravo 1.x already contain them.
/// </summary>
internal sealed record UserSettings
{
    private const string DateTemplatesName = "templates";

    public static UserSettings Default { get; } = new();

    /// <summary>
    /// Gets the user's choice about telemetry, or <see langword="null"/> if they haven't made one.
    /// <see cref="Telemetry.TelemetryConsent"/> decides whether Bravo can send it.
    /// </summary>
    // Bravo 1.x can't read null.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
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
    /// Gets a value indicating whether the user can use date templates of their own.
    /// <see cref="ApplicationPolicies.CustomTemplatesEnabled"/> can override this setting.
    /// </summary>
    public bool CustomTemplatesEnabled { get; init; } = true;

    /// <summary>
    /// Gets the web UI's own options, such as the language. Bravo stores them as they are.
    /// </summary>
    public JsonObject? CustomOptions { get; init; }

    /// <summary>
    /// Gets the user's own date templates. Bravo 1.x saved them among the web UI's options, so they're still there, but
    /// the web UI can't read or change them.
    /// </summary>
    [JsonIgnore]
    public JsonNode? DateTemplates => CustomOptions?[DateTemplatesName];

    /// <summary>
    /// Returns a copy of the settings with other date templates, or with none if the value is <see langword="null"/>.
    /// </summary>
    public UserSettings WithDateTemplates(JsonNode? templates)
    {
        if (templates is null && DateTemplates is null)
        {
            return this;
        }

        var options = CustomOptions?.DeepClone().AsObject() ?? [];
        options.Remove(DateTemplatesName);
        if (templates is not null)
        {
            options.Add(DateTemplatesName, templates.DeepClone());
        }

        return this with
        {
            CustomOptions = options,
        };
    }
}
