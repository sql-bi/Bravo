using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Bravo.Api.Tests.Contract;

/// <summary>
/// The OpenAPI schema transformer of the API. It corrects each generated schema where it does not describe the
/// JSON that the API reads and writes with the options of <c>JsonServiceCollectionExtensions.AddApiJson</c>.
/// </summary>
internal static class ContractSchema
{
    public static Task ApplyRulesAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        var type = context.JsonTypeInfo.Type;

        DescribeEnumAsString(schema, type);
        RemoveNull(schema);
        WriteDescriptionOnOneLine(schema);

        return Task.CompletedTask;
    }

    // The API serializes an enum as the name of its member. The generated schema lists the names without a type.
    private static void DescribeEnumAsString(OpenApiSchema schema, Type type)
    {
        var enumType = Nullable.GetUnderlyingType(type) ?? type;
        if (enumType.IsEnum)
        {
            schema.Type = JsonSchemaType.String;
        }
    }

    // The API omits a property without a value and never writes null, so no schema allows null: a property is
    // optional when the schema does not list it as required. ASP.NET Core generates the schema of a nullable enum
    // with null among its values.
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

    private static void WriteDescriptionOnOneLine(OpenApiSchema schema)
    {
        schema.Description = OnOneLine(schema.Description);
    }

    /// <summary>
    /// Returns <paramref name="description"/> with every run of white space replaced by one space. A description
    /// is the text of an XML documentation comment, which has the line breaks and the indentation of the source
    /// file.
    /// </summary>
    public static string? OnOneLine(string? description)
    {
        if (description is null)
        {
            return null;
        }

        var words = description.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        return string.Join(' ', words);
    }
}
