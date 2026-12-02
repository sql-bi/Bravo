using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bravo.Core.Settings;

namespace Bravo.Platform.Windows.Settings;

// The properties are declared in the order in which 1.0.x writes them, so that the file keeps that order.
/// <summary>
/// The <c>proxy</c> object of the settings file.
/// </summary>
internal sealed record ProxySettingsDocument
{
    [JsonPropertyName("type")]
    public JsonElement? Type { get; init; }

    [JsonPropertyName("useDefaultCredentials")]
    public JsonElement? UseDefaultCredentials { get; init; }

    [JsonPropertyName("address")]
    public JsonElement? Address { get; init; }

    [JsonPropertyName("bypassOnLocal")]
    public JsonElement? BypassOnLocal { get; init; }

    [JsonPropertyName("bypassList")]
    public JsonElement? BypassList { get; init; }

    /// <summary>
    /// The members that this version does not know, written by a later or an earlier version.
    /// </summary>
    /// <remarks>
    /// They are preserved and written back on save.
    /// </remarks>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownMembers { get; init; }

    /// <summary>
    /// Converts the <c>proxy</c> member of the settings file to proxy settings.
    /// </summary>
    /// <remarks>
    /// If the API would reject the address or the bypass list, all proxy settings fall back to their defaults.
    /// 1.0.x reads such a file in the same way.
    /// </remarks>
    public static ProxySettings ToSettings(JsonElement? member)
    {
        var document = Parse(member);
        var defaults = new ProxySettings();
        var settings = new ProxySettings
        {
            Type = DocumentMember.ToEnum(document.Type, defaults.Type),
            UseDefaultCredentials = DocumentMember.ToBoolean(document.UseDefaultCredentials, defaults.UseDefaultCredentials),
            Address = DocumentMember.ToText(document.Address),
            BypassOnLocal = DocumentMember.ToBoolean(document.BypassOnLocal, defaults.BypassOnLocal),
            BypassList = DocumentMember.ToText(document.BypassList),
        };

        var addressIsValid = settings.Address is null || ProxySettings.IsServerAddress(settings.Address);
        if (!addressIsValid || ProxySettings.FindInvalidBypassPatterns(settings.BypassList).Count > 0)
        {
            return defaults;
        }

        return settings;
    }

    /// <summary>
    /// Converts proxy settings to the <c>proxy</c> member of the settings file.
    /// </summary>
    /// <remarks>
    /// The unknown members of <paramref name="previous"/>, the <c>proxy</c> member that the file had, are
    /// preserved.
    /// </remarks>
    public static JsonElement FromSettings(ProxySettings settings, JsonElement? previous)
    {
        var document = Parse(previous) with
        {
            Type = JsonSerializer.SerializeToElement(settings.Type),
            UseDefaultCredentials = JsonSerializer.SerializeToElement(settings.UseDefaultCredentials),
            Address = JsonSerializer.SerializeToElement(settings.Address),
            BypassOnLocal = JsonSerializer.SerializeToElement(settings.BypassOnLocal),
            BypassList = JsonSerializer.SerializeToElement(settings.BypassList),
        };

        return JsonSerializer.SerializeToElement(document);
    }

    private static ProxySettingsDocument Parse(JsonElement? member)
    {
        // 1.0.x writes "proxy": null until the user changes a proxy setting. Null, like any other value that is not
        // a JSON object, is read as an empty document, which yields the default proxy settings.
        if (member is not { ValueKind: JsonValueKind.Object } value)
        {
            return new ProxySettingsDocument();
        }

        return value.Deserialize<ProxySettingsDocument>() ?? new ProxySettingsDocument();
    }
}
