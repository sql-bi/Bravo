using System.Text.Json;
using System.Text.Json.Nodes;
using Bravo.Core.Json;

namespace Bravo.Core.Settings;

/// <summary>
/// Converts the user's settings to and from the JSON in the settings file.
/// </summary>
internal static class UserSettingsSerializer
{
    private static readonly JsonDocumentOptions s_documentOptions = new()
    {
        AllowDuplicateProperties = false,
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private static readonly JsonSerializerOptions s_serializerOptions = new()
    {
        Converters =
        {
            new StrictJsonNumberEnumConverter<DiagnosticLevel>(),
            new StrictJsonNumberEnumConverter<ProxyType>(),
            new StrictJsonNumberEnumConverter<Theme>(),
        },
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    /// <summary>
    /// Reads the settings, using the default for any value that isn't valid.
    /// </summary>
    public static UserSettingsReadResult Deserialize(string json)
    {
        try
        {
            var members = JsonNode.Parse(json, documentOptions: s_documentOptions) as JsonObject
                ?? throw new JsonException("The file doesn't contain a JSON object.");
            var (settings, errors) = LenientJsonDeserializer.Deserialize<UserSettings>(members, s_serializerOptions);
            var error = errors.Count > 0 ? UserSettingsException.InvalidValues(errors) : null;

            return new UserSettingsReadResult(settings, error);
        }
        catch (JsonException exception)
        {
            return new UserSettingsReadResult(UserSettings.Default, UserSettingsException.InvalidFile(exception));
        }
    }

    public static string Serialize(UserSettings settings)
    {
        return JsonSerializer.Serialize(settings, s_serializerOptions);
    }
}
