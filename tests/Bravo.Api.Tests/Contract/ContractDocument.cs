using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Api.Problems;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Bravo.Api.Tests.Contract;

/// <summary>
/// The OpenAPI document transformer. It runs after the paths and schemas are generated and sets everything that
/// applies to the document as a whole: the <c>info</c> object, the <c>ProblemCode</c> schema, and the rules that
/// <see cref="ContractSchema"/> can't apply to a single schema.
/// </summary>
internal static class ContractDocument
{
    // The generated TypeScript client exposes this schema as the ProblemCode type, which the web UI uses to
    // select the text for a code.
    public const string ProblemCodeSchemaId = "ProblemCode";

    private const string ProblemMediaType = "application/problem+json";

    public static Task ApplyRulesAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        SetInfo(document);
        AddProblemMembers(document);

        var schemas = document.Components?.Schemas?.Values.OfType<OpenApiSchema>() ?? [];
        foreach (var schema in schemas)
        {
            RemoveNullAlternatives(schema);
            WriteMemberDescriptionsOnOneLine(schema);
        }

        return Task.CompletedTask;
    }

    // Use fixed values so that the document doesn't depend on the process that generates it. By default, the
    // title is the host's application name and the servers are the addresses the server listens on.
    private static void SetInfo(OpenApiDocument document)
    {
        document.Info = new OpenApiInfo
        {
            Title = "Bravo for Power BI",
            Description = "The host API, which the web UI calls on the loopback address.",

            // OpenAPI requires info.version, but the API isn't versioned because the host and the web UI ship
            // together.
            Version = "unversioned",
        };
        document.Servers = [];
    }

    // ProblemDetails has two extension members, code and traceId, that the generated schema doesn't include. The
    // codes are a closed set with a schema of its own, so the generated TypeScript client gets a type that lists
    // every possible code.
    private static void AddProblemMembers(OpenApiDocument document)
    {
        var codes = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Enum = [.. ProblemCodes.All.Select(code => JsonValue.Create(code))],
            Description = "Identifies what went wrong. The meaning of a code never changes, and every error "
                + "response has a code from this list.",
        };
        document.AddComponent(ProblemCodeSchemaId, codes);

        foreach (var problem in FindProblemSchemas(document))
        {
            problem.Properties ??= new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
            problem.Properties[ProblemCodes.MemberName] = new OpenApiSchemaReference(ProblemCodeSchemaId, document);
            problem.Properties["traceId"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Description = "The identifier of the request in the host log.",
            };

            problem.Required ??= new HashSet<string>(StringComparer.Ordinal);
            problem.Required.Add(ProblemCodes.MemberName);
        }
    }

    // The problem schemas are the schemas of the application/problem+json responses.
    private static List<OpenApiSchema> FindProblemSchemas(OpenApiDocument document)
    {
        return document.Paths.Values
            .SelectMany(path => path.Operations?.Values.AsEnumerable() ?? [])
            .SelectMany(operation => operation.Responses?.Values.AsEnumerable() ?? [])
            .SelectMany(response => response.Content?.AsEnumerable() ?? [])
            .Where(content => content.Key == ProblemMediaType)
            .Select(content => content.Value.Schema)
            .Select(schema => schema is OpenApiSchemaReference reference ? reference.Target : schema)
            .OfType<OpenApiSchema>()
            .Distinct()
            .ToList();
    }

    // A nullable property whose type has its own schema is generated as oneOf [null, schema]. The API never
    // writes null, so replace the property with the schema alone.
    private static void RemoveNullAlternatives(OpenApiSchema schema)
    {
        var properties = schema.Properties?.ToArray() ?? [];
        foreach (var (name, property) in properties)
        {
            if (property.OneOf is [{ Type: JsonSchemaType.Null }, var value])
            {
                schema.Properties![name] = value;
            }
        }
    }

    // A property whose type has its own schema is a reference, and its description is stored on the reference.
    // Use Reference.Description, which holds only the text written on the reference.
    // OpenApiSchemaReference.Description falls back to the target schema's description, which must not be
    // copied here.
    private static void WriteMemberDescriptionsOnOneLine(OpenApiSchema schema)
    {
        var references = schema.Properties?.Values.OfType<OpenApiSchemaReference>() ?? [];
        foreach (var reference in references)
        {
            reference.Reference.Description = ContractSchema.ToSingleLine(reference.Reference.Description);
        }
    }
}
