using System;
using System.Text.Json;

namespace Bravo.Platform.Windows.Settings;

/// <summary>
/// Converts a JSON member of the settings file to the value of a setting.
/// </summary>
/// <remarks>
/// A member that is missing, has the wrong JSON type or is out of range yields the default value of that setting,
/// so an invalid member never invalidates the rest of the file. An enum is read from its number, which is how
/// 1.0.x writes it.
/// </remarks>
internal static class DocumentMember
{
    public static bool ToBoolean(JsonElement? member, bool defaultValue)
    {
        return member?.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => defaultValue,
        };
    }

    public static TEnum ToEnum<TEnum>(JsonElement? member, TEnum defaultValue)
        where TEnum : struct, Enum
    {
        if (member is not { ValueKind: JsonValueKind.Number } number || !number.TryGetInt32(out var value))
        {
            return defaultValue;
        }

        var candidate = (TEnum)Enum.ToObject(typeof(TEnum), value);

        return Enum.IsDefined(candidate) ? candidate : defaultValue;
    }

    /// <summary>
    /// Returns the string value of the member, or <see langword="null"/> if the member is missing, is not a
    /// string, or is empty or white space.
    /// </summary>
    /// <remarks>
    /// The API also reads an empty or white-space string as no value.
    /// </remarks>
    public static string? ToText(JsonElement? member)
    {
        if (member is not { ValueKind: JsonValueKind.String } text)
        {
            return null;
        }

        var value = text.GetString();

        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
