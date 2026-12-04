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
    /// Adds the services that generate the OpenAPI document for the API.
    /// </summary>
    /// <remarks>
    /// Only tests generate the document, so the application doesn't need to ship the
    /// <c>Microsoft.AspNetCore.OpenApi</c> package.
    /// </remarks>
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

    // A JsonElement property can hold any JSON value. Without a reference ID, its schema is written inline, which
    // keeps a schema named after the .NET type out of the document.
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
