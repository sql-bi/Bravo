using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bravo.Core.Json;

/// <summary>
/// Deserializes a JSON object one member at a time, so that an invalid value doesn't affect the others.
/// </summary>
internal static class LenientJsonDeserializer
{
    /// <summary>
    /// Creates an object from the valid members. All other properties keep their initial values.
    /// </summary>
    public static LenientJsonResult<T> Deserialize<T>(JsonObject members, JsonSerializerOptions options)
    {
        var validMembers = new JsonObject();
        var errors = new List<JsonMemberError>();

        foreach (var member in members)
        {
            var error = Validate<T>(member, options);
            if (error is null)
            {
                validMembers.Add(member.Key, member.Value?.DeepClone());
            }
            else
            {
                errors.Add(error);
            }
        }

        return new LenientJsonResult<T>(validMembers.Deserialize<T>(options)!, errors);
    }

    private static JsonMemberError? Validate<T>(KeyValuePair<string, JsonNode?> member, JsonSerializerOptions options)
    {
        var objectWithOneMember = new JsonObject
        {
            [member.Key] = member.Value?.DeepClone(),
        };

        try
        {
            objectWithOneMember.Deserialize<T>(options);

            return null;
        }
        catch (JsonException exception)
        {
            return new JsonMemberError(member.Key, exception);
        }
    }
}
