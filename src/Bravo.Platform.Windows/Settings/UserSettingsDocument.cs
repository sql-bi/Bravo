using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bravo.Core.Settings;

namespace Bravo.Platform.Windows.Settings;

// 1.0.x reads and writes the same file, for example as a portable copy or after a downgrade, so 1.0.x must be able
// to read what this type writes.
//
// Every member is a JsonElement instead of a typed property. A typed property would make the deserialization of
// the whole file fail when its member has the wrong JSON type. With JsonElement, DocumentMember converts each
// member on its own and falls back to the default of that one setting.
//
// To add a setting, add a property here and to UserSettings. Its JSON name can never change afterwards. 1.0.x
// does not preserve the members that it does not know: once a 1.0.x has saved the file, a setting that 1.0.x does
// not know is missing from the file and reads as its default.
//
// The file deliberately has no format version member. The format cannot change while a 1.0.x may still read the
// file, and 1.0.x would drop the member on its next save.
/// <summary>
/// The JSON document of the settings file, in the format of 1.0.x: the same member names in the same order,
/// enums as numbers, indented.
/// </summary>
internal sealed record UserSettingsDocument
{
    // The same options as 1.0.x. Deliberately no JsonStringEnumConverter: 1.0.x reads an enum only as a number.
    // An enum written as a name makes 1.0.x discard the whole file and start with the default settings.
    private static readonly JsonSerializerOptions s_options = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
    };

    [JsonPropertyName("telemetryEnabled")]
    public JsonElement? TelemetryEnabled { get; init; }

    [JsonPropertyName("diagnosticLevel")]
    public JsonElement? DiagnosticLevel { get; init; }

    [JsonPropertyName("updateCheckEnabled")]
    public JsonElement? UpdateCheckEnabled { get; init; }

    [JsonPropertyName("theme")]
    public JsonElement? Theme { get; init; }

    [JsonPropertyName("proxy")]
    public JsonElement? Proxy { get; init; }

    [JsonPropertyName("useSystemBrowserForAuthentication")]
    public JsonElement? UseSystemBrowserForAuthentication { get; init; }

    [JsonPropertyName("customTemplatesEnabled")]
    public JsonElement? CustomTemplatesEnabled { get; init; }

    [JsonPropertyName("customOptions")]
    public JsonElement? CustomOptions { get; init; }

    /// <summary>
    /// The members that this version does not know, such as <c>updateChannel</c> of 1.0.x or a setting that a
    /// later version added.
    /// </summary>
    /// <remarks>
    /// They are preserved and written back on save, after the known members.
    /// </remarks>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownMembers { get; init; }

    /// <exception cref="JsonException">The text is not a JSON object.</exception>
    public static UserSettingsDocument Parse(string text)
    {
        return JsonSerializer.Deserialize<UserSettingsDocument>(text, s_options)
            ?? throw new JsonException("The text is null, not an object.");
    }

    public byte[] ToUtf8Bytes()
    {
        return JsonSerializer.SerializeToUtf8Bytes(this, s_options);
    }

    public UserSettings ToSettings()
    {
        var defaults = UserSettings.Default;

        return new UserSettings
        {
            TelemetryEnabled = DocumentMember.ToBoolean(TelemetryEnabled, defaults.TelemetryEnabled),
            DiagnosticLevel = DocumentMember.ToEnum(DiagnosticLevel, defaults.DiagnosticLevel),
            UpdateCheckEnabled = DocumentMember.ToBoolean(UpdateCheckEnabled, defaults.UpdateCheckEnabled),
            Theme = DocumentMember.ToEnum(Theme, defaults.Theme),
            Proxy = ProxySettingsDocument.ToSettings(Proxy),
            UseSystemBrowserForAuthentication = DocumentMember.ToBoolean(
                UseSystemBrowserForAuthentication,
                defaults.UseSystemBrowserForAuthentication),
            CustomTemplatesEnabled = DocumentMember.ToBoolean(CustomTemplatesEnabled, defaults.CustomTemplatesEnabled),
            CustomOptions = CustomOptions is { ValueKind: not JsonValueKind.Null } options ? options : null,
        };
    }

    /// <summary>
    /// Returns a document with the values of <paramref name="settings"/>.
    /// </summary>
    /// <remarks>
    /// The unknown members of this document are preserved.
    /// </remarks>
    public UserSettingsDocument WithSettings(UserSettings settings)
    {
        return this with
        {
            TelemetryEnabled = JsonSerializer.SerializeToElement(settings.TelemetryEnabled),
            DiagnosticLevel = JsonSerializer.SerializeToElement(settings.DiagnosticLevel),
            UpdateCheckEnabled = JsonSerializer.SerializeToElement(settings.UpdateCheckEnabled),
            Theme = JsonSerializer.SerializeToElement(settings.Theme),
            Proxy = ProxySettingsDocument.FromSettings(settings.Proxy, Proxy),
            UseSystemBrowserForAuthentication = JsonSerializer.SerializeToElement(settings.UseSystemBrowserForAuthentication),
            CustomTemplatesEnabled = JsonSerializer.SerializeToElement(settings.CustomTemplatesEnabled),
            CustomOptions = settings.CustomOptions,
        };
    }
}
