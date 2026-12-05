using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bravo.Core.Settings;

namespace Bravo.Platform.Windows.Settings;

public sealed partial class FileUserSettingsStore
{
    // Other versions of the application read and write the same file, for example when a portable copy runs
    // on the same computer. Every version must be able to read what this type writes, so the format can't
    // change, and the file has no format version member.
    //
    // Every property is a JsonElement instead of a typed value. With typed properties, one member with the
    // wrong JSON type would make the whole file fail to deserialize. With JsonElement, each member is converted
    // on its own, and a member that can't be converted gets the default value of its setting.
    //
    // To add a setting, add a property here and to UserSettings. Its JSON name can never change afterward. A
    // version that doesn't have the setting might not write it back, so the setting must work when it reverts
    // to its default.
    /// <summary>
    /// The JSON document in the settings file. The members have fixed names and a fixed order, enumeration
    /// values are written as numbers, and the text is indented.
    /// </summary>
    private sealed record UserSettingsDocument
    {
        // There's no JsonStringEnumConverter, because other versions read an enumeration value only as a number.
        // A value written as a name makes them discard the whole file.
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
        /// Gets the file members that this version has no setting for, such as <c>updateChannel</c> or a setting
        /// that a later version added. A save writes them back, after the other members.
        /// </summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? ExtensionData { get; init; }

        /// <exception cref="JsonException">The text isn't a JSON object.</exception>
        public static UserSettingsDocument Parse(string json)
        {
            return JsonSerializer.Deserialize<UserSettingsDocument>(json, s_options)
                ?? throw new JsonException("The settings file contains null instead of an object.");
        }

        public byte[] ToUtf8Bytes()
        {
            return JsonSerializer.SerializeToUtf8Bytes(this, s_options);
        }

        /// <summary>
        /// Converts the document to settings, and adds the name of each member that isn't valid to
        /// <paramref name="invalidMembers"/>.
        /// </summary>
        public UserSettings ToSettings(List<string> invalidMembers)
        {
            var defaults = UserSettings.Default;

            return new UserSettings
            {
                TelemetryEnabled = GetBoolean(TelemetryEnabled, defaults.TelemetryEnabled, "telemetryEnabled", invalidMembers),
                DiagnosticLevel = GetEnum(DiagnosticLevel, defaults.DiagnosticLevel, "diagnosticLevel", invalidMembers),
                UpdateCheckEnabled = GetBoolean(UpdateCheckEnabled, defaults.UpdateCheckEnabled, "updateCheckEnabled", invalidMembers),
                Theme = GetEnum(Theme, defaults.Theme, "theme", invalidMembers),
                Proxy = ProxySettingsDocument.ToSettings(Proxy, invalidMembers),
                UseSystemBrowserForAuthentication = GetBoolean(
                    UseSystemBrowserForAuthentication,
                    defaults.UseSystemBrowserForAuthentication,
                    "useSystemBrowserForAuthentication",
                    invalidMembers),
                CustomTemplatesEnabled = GetBoolean(
                    CustomTemplatesEnabled,
                    defaults.CustomTemplatesEnabled,
                    "customTemplatesEnabled",
                    invalidMembers),
                CustomOptions = CustomOptions is { ValueKind: not JsonValueKind.Null } options ? options : null,
            };
        }

        /// <summary>
        /// Returns a copy of this document with the values of the specified settings. The copy keeps the
        /// members that aren't settings.
        /// </summary>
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

    // The properties are declared in the order in which the file has them.
    /// <summary>
    /// The <c>proxy</c> object in the settings file.
    /// </summary>
    private sealed record ProxySettingsDocument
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
        /// Gets the object members that this version has no proxy setting for. A save writes them back.
        /// </summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? ExtensionData { get; init; }

        /// <summary>
        /// Converts the <c>proxy</c> member of the settings file to proxy settings. If the API would reject the
        /// address or the bypass list, every proxy setting gets its default value.
        /// </summary>
        public static ProxySettings ToSettings(JsonElement? member, List<string> invalidMembers)
        {
            // The member is null if the user never changed a proxy setting.
            if (member is not { ValueKind: not JsonValueKind.Null } value)
            {
                return new ProxySettings();
            }

            if (value.ValueKind != JsonValueKind.Object)
            {
                invalidMembers.Add("proxy");
                return new ProxySettings();
            }

            var document = Parse(value);
            var defaults = new ProxySettings();
            var settings = new ProxySettings
            {
                Type = GetEnum(document.Type, defaults.Type, "proxy.type", invalidMembers),
                UseDefaultCredentials = GetBoolean(
                    document.UseDefaultCredentials,
                    defaults.UseDefaultCredentials,
                    "proxy.useDefaultCredentials",
                    invalidMembers),
                Address = GetString(document.Address, "proxy.address", invalidMembers),
                BypassOnLocal = GetBoolean(document.BypassOnLocal, defaults.BypassOnLocal, "proxy.bypassOnLocal", invalidMembers),
                BypassList = GetString(document.BypassList, "proxy.bypassList", invalidMembers),
            };

            var isAddressValid = settings.Address is null || ProxySettings.IsValidAddress(settings.Address);
            if (!isAddressValid || ProxySettings.GetInvalidBypassPatterns(settings.BypassList).Count > 0)
            {
                invalidMembers.Add("proxy");
                return defaults;
            }

            return settings;
        }

        /// <summary>
        /// Converts proxy settings to the <c>proxy</c> member of the settings file.
        /// <paramref name="previous"/> is the member that the file had, and the result keeps its members that
        /// aren't proxy settings.
        /// </summary>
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

        // A member that isn't an object, including null, is read as an empty document.
        private static ProxySettingsDocument Parse(JsonElement? member)
        {
            if (member is not { ValueKind: JsonValueKind.Object } value)
            {
                return new ProxySettingsDocument();
            }

            return value.Deserialize<ProxySettingsDocument>()!;
        }
    }

    // The three methods below convert a member of the settings file to the value of a setting. A member that is
    // missing gets the default value of that setting. So does a member that has the wrong JSON type or is out of
    // range, and its name is added to the list of invalid members. An invalid member never invalidates the rest
    // of the file.
    private static bool GetBoolean(JsonElement? member, bool defaultValue, string name, List<string> invalidMembers)
    {
        switch (member?.ValueKind)
        {
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            case null:
                return defaultValue;
            default:
                invalidMembers.Add(name);
                return defaultValue;
        }
    }

    private static TEnum GetEnum<TEnum>(JsonElement? member, TEnum defaultValue, string name, List<string> invalidMembers)
        where TEnum : struct, Enum
    {
        if (member is null)
        {
            return defaultValue;
        }

        if (member is { ValueKind: JsonValueKind.Number } number && number.TryGetInt32(out var value))
        {
            var candidate = (TEnum)Enum.ToObject(typeof(TEnum), value);
            if (Enum.IsDefined(candidate))
            {
                return candidate;
            }
        }

        invalidMembers.Add(name);

        return defaultValue;
    }

    // An empty or white-space string is no value, as it is for the API. So is null, which the file has for a
    // string that the user never set.
    private static string? GetString(JsonElement? member, string name, List<string> invalidMembers)
    {
        switch (member?.ValueKind)
        {
            case JsonValueKind.String:
                var value = member.Value.GetString();
                return string.IsNullOrWhiteSpace(value) ? null : value;
            case null or JsonValueKind.Null:
                return null;
            default:
                invalidMembers.Add(name);
                return null;
        }
    }
}
