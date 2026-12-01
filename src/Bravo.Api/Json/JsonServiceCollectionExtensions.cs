using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Api.Json;

internal static class JsonServiceCollectionExtensions
{
    /// <summary>
    /// Configures the JSON serialization of every request and response body.
    /// </summary>
    public static IServiceCollection AddApiJson(this IServiceCollection services)
    {
        // The options start from JsonSerializerDefaults.Web, which writes camelCase property names. An unknown
        // property of a request is ignored, the default of System.Text.Json. ContractSchema and ContractDocument
        // (tests/Bravo.Api.Tests/Contract/) make the OpenAPI document describe the rules below: change them together.
        return services.ConfigureHttpJsonOptions(options =>
        {
            var json = options.SerializerOptions;

            // An enum is serialized as the name of its member, such as "Custom". A number is rejected in a request.
            json.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));

            // JsonSerializerDefaults.Web also reads a number from a JSON string. Strict accepts only a JSON number.
            json.NumberHandling = JsonNumberHandling.Strict;

            // A property without a value is omitted: the API never writes null. In a request, null is read as
            // an omitted property for a nullable property, and is an error for a non-nullable one.
            json.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            json.RespectNullableAnnotations = true;
        });
    }
}
