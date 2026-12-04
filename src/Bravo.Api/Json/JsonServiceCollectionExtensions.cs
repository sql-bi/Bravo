using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Api.Json;

internal static class JsonServiceCollectionExtensions
{
    /// <summary>
    /// Configures JSON serialization for all request and response bodies.
    /// </summary>
    public static IServiceCollection AddApiJson(this IServiceCollection services)
    {
        // The options start from JsonSerializerDefaults.Web, which uses camelCase property names and ignores
        // unknown properties in a request. The OpenAPI document must describe the rules that follow, so update
        // ContractSchema and ContractDocument (tests/Bravo.Api.Tests/Contract) whenever these rules change.
        return services.ConfigureHttpJsonOptions(options =>
        {
            var json = options.SerializerOptions;

            // Serialize enums as member names, such as "Custom", and reject numeric values in requests.
            json.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));

            // JsonSerializerDefaults.Web also accepts numbers written as JSON strings. Strict accepts only JSON
            // numbers.
            json.NumberHandling = JsonNumberHandling.Strict;

            // Never write null. A property without a value is omitted instead. In a request, null is treated as
            // an omitted property if the property is nullable, and as an error otherwise.
            json.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            json.RespectNullableAnnotations = true;
        });
    }
}
