using System;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace Bravo.Api.Tests.Contract;

internal static class ContractServiceCollectionExtensions
{
    public const string DocumentName = "bravo";

    /// <summary>
    /// Registers the services that generate the OpenAPI document of the API. They are in the test project because
    /// only a test generates the document: the application does not serve it, so <c>Bravo.Api</c> has no reference
    /// to the <c>Microsoft.AspNetCore.OpenApi</c> package and the application does not ship it.
    /// </summary>
    public static IServiceCollection AddApiContract(this IServiceCollection services)
    {
        return services.AddOpenApi(DocumentName, options =>
        {
            options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
            options.CreateSchemaReferenceId = CreateSchemaReferenceId;
            options.AddSchemaTransformer(ContractSchema.ApplyRulesAsync);
            options.AddDocumentTransformer(ContractDocument.ApplyRulesAsync);
        });
    }

    // A JsonElement property holds any JSON value. Without a schema reference ID its schema is written inline, so
    // the document has no schema named after the .NET type JsonElement.
    private static string? CreateSchemaReferenceId(JsonTypeInfo typeInfo)
    {
        var type = Nullable.GetUnderlyingType(typeInfo.Type) ?? typeInfo.Type;
        if (type == typeof(JsonElement))
        {
            return null;
        }

        return OpenApiOptions.CreateDefaultSchemaReferenceId(typeInfo);
    }
}
