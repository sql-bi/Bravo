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
/// The OpenAPI document transformer of the API. It runs after ASP.NET Core has generated the paths and the schemas,
/// and sets what belongs to the whole document: its <c>info</c>, the <c>ProblemCode</c> schema, and the rules that
/// <see cref="ContractSchema"/> cannot apply to one schema alone.
/// </summary>
internal static class ContractDocument
{
    // The name of the schema that lists the problem codes. The schema of every problem details response refers to
    // it, and the generated TypeScript client has it as the type ProblemCode, which web/model/problem-texts.ts
    // uses.
    public const string ProblemCodeSchemaId = "ProblemCode";

    private const string ProblemMediaType = "application/problem+json";

    public static Task ApplyRulesAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        Describe(document);
        AddProblemMembers(document);

        var schemas = document.Components?.Schemas?.Values.OfType<OpenApiSchema>() ?? [];
        foreach (var schema in schemas)
        {
            RemoveNullAlternatives(schema);
            WriteMemberDescriptionsOnOneLine(schema);
        }

        return Task.CompletedTask;
    }

    // A property whose type has a schema of its own is a reference to that schema, and its description is stored on
    // the reference. Reference.Description is only the description written on the reference: the Description
    // property of OpenApiSchemaReference falls back to the description of the target schema, which must not be
    // copied here.
    private static void WriteMemberDescriptionsOnOneLine(OpenApiSchema schema)
    {
        var references = schema.Properties?.Values.OfType<OpenApiSchemaReference>() ?? [];
        foreach (var reference in references)
        {
            reference.Reference.Description = ContractSchema.OnOneLine(reference.Reference.Description);
        }
    }

    // Fixed values, so that the document does not depend on the process that produces it. By default ASP.NET Core
    // takes the title from the application name of the host, and the servers from the addresses that the server
    // listens on.
    private static void Describe(OpenApiDocument document)
    {
        document.Info = new OpenApiInfo
        {
            Title = "Bravo for Power BI",
            Description = "The API of the host, which the user interface calls on the loopback address.",

            // OpenAPI requires info.version. The API has no version, in its routes or elsewhere: the host and the
            // web UI ship together, so they are never of different versions.
            Version = "unversioned",
        };
        document.Servers = [];
    }

    // Adds code and traceId to the schemas of the problem details responses. Both are extension members of
    // ProblemDetails in a response, which the generated schema does not show. The codes are a closed set in a schema
    // of their own, so the generated TypeScript client has a type with every code that a response can have.
    private static void AddProblemMembers(OpenApiDocument document)
    {
        var codes = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Enum = [.. ProblemCodes.All.Select(code => JsonValue.Create(code))],
            Description = "What went wrong, as a name that never changes meaning. No error answer has a code "
                + "outside this list.",
        };
        document.AddComponent(ProblemCodeSchemaId, codes);

        foreach (var problem in FindProblemSchemas(document))
        {
            problem.Properties ??= new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
            problem.Properties[ProblemCodes.MemberName] = new OpenApiSchemaReference(ProblemCodeSchemaId, document);
            problem.Properties["traceId"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Description = "The identifier of the request in the log of the host.",
            };

            problem.Required ??= new HashSet<string>(StringComparer.Ordinal);
            problem.Required.Add(ProblemCodes.MemberName);
        }
    }

    // The problem schemas are the schemas of the application/problem+json responses of the routes.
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

    // ASP.NET Core generates a nullable property whose type has a schema of its own as oneOf [null, that schema].
    // The API never writes null (JsonServiceCollectionExtensions), so the property becomes that schema alone. It
    // is optional because the schema does not list it as required.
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
}
