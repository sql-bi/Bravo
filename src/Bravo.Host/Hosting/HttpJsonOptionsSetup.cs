using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace Bravo.Host.Hosting;

/// <summary>
/// Applies the rules of <see cref="JsonSerializerOptions.Strict"/> one by one on top of the web defaults, because
/// ASP.NET Core creates the options itself and the preset can't replace them.
/// </summary>
internal sealed class HttpJsonOptionsSetup : IConfigureOptions<JsonOptions>
{
    public void Configure(JsonOptions options)
    {
        var serializerOptions = options.SerializerOptions;

        serializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        serializerOptions.Converters.Add(
            new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        serializerOptions.PropertyNameCaseInsensitive = false;
        serializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
        serializerOptions.AllowDuplicateProperties = false;
        serializerOptions.RespectNullableAnnotations = true;
        serializerOptions.RespectRequiredConstructorParameters = true;
    }
}
