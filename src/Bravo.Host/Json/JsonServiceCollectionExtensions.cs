using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Json;

internal static class JsonServiceCollectionExtensions
{
    public static IServiceCollection ConfigureBravoHttpJsonOptions(this IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(jsonOptions =>
        {
            var serializerOptions = jsonOptions.SerializerOptions;

            serializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            var enumConverter = new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
            serializerOptions.Converters.Add(enumConverter);

            // ASP.NET Core creates these options from the web defaults and doesn't let them be replaced, so this sets
            // every property where JsonSerializerOptions.Strict differs from those defaults, except the camelCase
            // names.
            serializerOptions.PropertyNameCaseInsensitive = false;
            serializerOptions.NumberHandling = JsonNumberHandling.Strict;
            serializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
            serializerOptions.AllowDuplicateProperties = false;
            serializerOptions.RespectNullableAnnotations = true;
            serializerOptions.RespectRequiredConstructorParameters = true;
        });

        return services;
    }
}
