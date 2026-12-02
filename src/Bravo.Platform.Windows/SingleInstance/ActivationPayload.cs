using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bravo.Core.Activation;

namespace Bravo.Platform.Windows.SingleInstance;

// The owner that decodes the payload can be another version of the application: a change that it would misread
// must increment HandOverFrame.Version.
/// <summary>
/// Encodes an <see cref="ActivationRequest"/> as the payload of a hand-over message: a JSON object in UTF-8,
/// with camelCase property names and without the properties that are <see langword="null"/>.
/// </summary>
public static class ActivationPayload
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static byte[] Encode(ActivationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return JsonSerializer.SerializeToUtf8Bytes(request, s_options);
    }

    public static bool TryDecode(ReadOnlySpan<byte> payload, [NotNullWhen(true)] out ActivationRequest? request)
    {
        try
        {
            request = JsonSerializer.Deserialize<ActivationRequest>(payload, s_options);
        }
        catch (JsonException)
        {
            request = null;
            return false;
        }

        // A JSON null for commandLineErrors leaves the ImmutableArray uninitialized, and enumerating it would
        // throw: such a payload is rejected.
        if (request is null || request.CommandLineErrors.IsDefault)
        {
            request = null;
            return false;
        }

        return true;
    }
}
