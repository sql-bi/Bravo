using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bravo.Core.Json;

/// <summary>
/// Converts an enum to and from a JSON number, and rejects numbers that the enum doesn't define.
/// </summary>
internal sealed class StrictJsonNumberEnumConverter<TEnum> : JsonConverter<TEnum>
    where TEnum : struct, Enum
{
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = (TEnum)Enum.ToObject(typeof(TEnum), reader.GetInt32());

        // Don't add a message: without one, the serializer writes its own, which includes the path of the value.
        return Enum.IsDefined(value) ? value : throw new JsonException();
    }

    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
    {
        writer.WriteNumberValue(Convert.ToInt32(value));
    }
}
