using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Bravo.Api.Tests.Contract;

/// <summary>
/// The OpenAPI schema transformer. It corrects generated schemas that don't match the JSON the API actually
/// reads and writes with the options configured by <c>AddApiJson</c>.
/// </summary>
internal static class ContractSchema
{
    public static Task ApplyRulesAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        DescribeEnumAsString(schema, context.JsonTypeInfo.Type);
        RemoveNull(schema);
        schema.Description = ToSingleLine(schema.Description);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Replaces each run of white space with a single space. A description comes from an XML documentation
    /// comment and still has the line breaks and indentation of the source file.
    /// </summary>
    public static string? ToSingleLine(string? description)
    {
        if (description is null)
        {
            return null;
        }

        var words = description.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        return string.Join(' ', words);
    }

    // The API writes enums as member names, but the generated schema lists the names without a type.
    private static void DescribeEnumAsString(OpenApiSchema schema, Type type)
    {
        var enumType = Nullable.GetUnderlyingType(type) ?? type;
        if (enumType.IsEnum)
        {
            schema.Type = JsonSchemaType.String;
        }
    }

    // The API omits properties that have no value and never writes null, so no schema should allow null. A
    // property is optional if the schema doesn't list it as required. The generated schema for a nullable enum
    // includes null among its values.
    private static void RemoveNull(OpenApiSchema schema)
    {
        if (schema.Type is { } type && type != JsonSchemaType.Null)
        {
            schema.Type = type & ~JsonSchemaType.Null;
        }

        if (schema.Enum is { } values)
        {
            schema.Enum = [.. values.Where(value => value is not null)];
        }
    }
}
