using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Api.Problems;
using Bravo.Core.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Xunit;

namespace Bravo.Api.Tests.Contract;

// src/Bravo.Api/openapi.json is the contract between the host and the web UI, and the TypeScript client of the
// web UI is generated from it. These tests generate the OpenAPI document from the routes and compare it with
// the file, so that a change to the API and the change to the file are made in the same commit.
//
// The document isn't generated at build time with Microsoft.Extensions.ApiDescription.Server because that tool
// runs the application entry point, which opens the main window.
// https://learn.microsoft.com/aspnet/core/fundamentals/openapi/aspnetcore-openapi#generate-openapi-documents-at-build-time
public sealed class OpenApiDocumentTests
{
    private const string FilePath = "src/Bravo.Api/openapi.json";

    private const string WriteCommand = "dotnet test --project tests/Bravo.Api.Tests -c Release --explicit only";

    [Fact]
    public async Task Document_GeneratedFromTheRoutes_IsTheContractFile()
    {
        var generated = Normalize(await GenerateDocumentAsync());
        var file = await File.ReadAllTextAsync(FindFile(), TestContext.Current.CancellationToken);

        var difference = FindFirstDifference(Normalize(file), generated);

        Assert.True(
            difference is null,
            $"""
            The API doesn't match {FilePath}. {difference}
            If the change is intended, write the file again and commit it:
              {WriteCommand}
            """);
    }

    // Not a test. It overwrites src/Bravo.Api/openapi.json with the generated document. Because the test is
    // explicit, it runs only with "--explicit only" and is reported as skipped in every other run.
    [Fact(Explicit = true)]
    public async Task WriteContractFile()
    {
        // The file has LF line endings, whatever the operating system, and a final line break.
        var generated = Normalize(await GenerateDocumentAsync()) + "\n";

        await File.WriteAllTextAsync(FindFile(), generated, new UTF8Encoding(false), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Document_NoSchema_AllowsNull()
    {
        using var document = JsonDocument.Parse(await GenerateDocumentAsync());

        var nullable = Descendants(document.RootElement).Where(AllowsNull).Select(schema => schema.GetRawText());

        Assert.Empty(nullable);
    }

    [Fact]
    public async Task Document_NoDescription_HasALineBreak()
    {
        using var document = JsonDocument.Parse(await GenerateDocumentAsync());

        var broken = Descendants(document.RootElement)
            .Where(element => element.TryGetProperty("description", out var description)
                && description.ValueKind == JsonValueKind.String
                && description.GetString()!.AsSpan().ContainsAny('\r', '\n'))
            .Select(element => element.GetRawText());

        Assert.Empty(broken);
    }

    [Fact]
    public async Task Document_EveryEnum_IsAString()
    {
        using var document = JsonDocument.Parse(await GenerateDocumentAsync());

        var enums = Descendants(document.RootElement).Where(element => element.TryGetProperty("enum", out _)).ToList();

        Assert.NotEmpty(enums);
        Assert.All(enums, schema => Assert.Equal("string", schema.GetProperty("type").GetString()));
    }

    [Fact]
    public async Task Document_EveryOperation_HasAnIdATagAndTheResponsesOfEveryRoute()
    {
        using var document = JsonDocument.Parse(await GenerateDocumentAsync());

        var operations = document.RootElement.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject())
            .Select(operation => operation.Value)
            .ToList();

        Assert.NotEmpty(operations);
        Assert.All(operations, operation =>
        {
            Assert.False(string.IsNullOrEmpty(operation.GetProperty("operationId").GetString()));
            Assert.NotEqual(0, operation.GetProperty("tags").GetArrayLength());
            Assert.True(HasProblemResponse(operation, "401") && HasProblemResponse(operation, "500"), operation.GetRawText());
        });
    }

    // The generated TypeScript client exposes the ProblemCode schema as a type, and the web UI needs a text for
    // every code.
    [Fact]
    public async Task Document_ProblemCode_ListsExactlyTheCodesThatTheHostWrites()
    {
        using var document = JsonDocument.Parse(await GenerateDocumentAsync());
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        string[] expected = [.. Enum.GetNames<ApiProblemCode>(), .. Enum.GetNames<ErrorCode>()];

        var listed = schemas.GetProperty("ProblemCode").GetProperty("enum").EnumerateArray().Select(code => code.GetString());
        var problems = schemas.EnumerateObject().Where(HasCode).ToList();

        Assert.Equal(expected, listed);
        Assert.Equal(["HttpValidationProblemDetails", "ProblemDetails"], problems.Select(problem => problem.Name).Order());
        Assert.All(problems, problem => Assert.Equal("#/components/schemas/ProblemCode", GetCodeReference(problem.Value)));
    }

    // Validation code and OpenAPI descriptions are generated only for public types. Neither the build nor the
    // generator reports a request or response type that isn't public.
    [Fact]
    public async Task Document_EveryRequestAndResponseType_IsPublic()
    {
        using var document = JsonDocument.Parse(await GenerateDocumentAsync());
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var schemaNames = schemas.EnumerateObject().Select(schema => schema.Name).ToHashSet();

        var types = typeof(ApiOptions).Assembly.GetTypes().Where(type => schemaNames.Contains(type.Name)).ToList();

        Assert.NotEmpty(types);
        Assert.All(types, type => Assert.True(type.IsPublic, $"{type.FullName} is in the document and is not public."));
    }

    // Builds the API with AddApi and UseApi, as the application does, and then adds the OpenAPI services, which
    // the application doesn't register.
    private static async Task<string> GenerateDocumentAsync()
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseTestServer();
        builder.Services.AddTestHostServices();
        builder.Services.AddApi();
        builder.Services.AddApiContract();

        await using var app = builder.Build();
        app.UseApi();
        await app.StartAsync(TestContext.Current.CancellationToken);

        var provider = app.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>(
            ContractServiceCollectionExtensions.DocumentName);
        var document = await provider.GetOpenApiDocumentAsync(TestContext.Current.CancellationToken);

        return await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, TestContext.Current.CancellationToken);
    }

    private static string Normalize(string text)
    {
        return text.ReplaceLineEndings("\n").TrimEnd('\n');
    }

    // Returns a description of the first line that differs, or null if the two texts are equal.
    private static string? FindFirstDifference(string file, string generated)
    {
        var fileLines = file.Split('\n');
        var generatedLines = generated.Split('\n');
        for (var index = 0; index < Math.Max(fileLines.Length, generatedLines.Length); index++)
        {
            var fileLine = fileLines.ElementAtOrDefault(index);
            var generatedLine = generatedLines.ElementAtOrDefault(index);
            if (fileLine != generatedLine)
            {
                return $"""
                    The first difference is at line {index + 1}.
                      File: {fileLine ?? "(end of file)"}
                      API:  {generatedLine ?? "(end of document)"}
                    """;
            }
        }

        return null;
    }

    // In JSON Schema, the type keyword is either a type name or an array of type names. An enum can also list
    // null as a value.
    private static bool AllowsNull(JsonElement schema)
    {
        if (schema.TryGetProperty("type", out var type) && type.GetRawText().Contains("null", StringComparison.Ordinal))
        {
            return true;
        }

        return schema.TryGetProperty("enum", out var values)
            && values.EnumerateArray().Any(value => value.ValueKind == JsonValueKind.Null);
    }

    private static bool HasCode(JsonProperty schema)
    {
        return schema.Value.TryGetProperty("properties", out var properties)
            && properties.TryGetProperty(ProblemCodes.MemberName, out _);
    }

    private static string? GetCodeReference(JsonElement problem)
    {
        return problem.GetProperty("properties").GetProperty(ProblemCodes.MemberName).GetProperty("$ref").GetString();
    }

    private static bool HasProblemResponse(JsonElement operation, string status)
    {
        return operation.GetProperty("responses").TryGetProperty(status, out var response)
            && response.GetProperty("content").TryGetProperty("application/problem+json", out _);
    }

    // Returns every JSON object in the document, at any depth.
    private static IEnumerable<JsonElement> Descendants(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            yield return element;
        }

        var children = element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().Select(property => property.Value),
            JsonValueKind.Array => element.EnumerateArray(),
            _ => [],
        };
        foreach (var descendant in children.SelectMany(Descendants))
        {
            yield return descendant;
        }
    }

    private static string FindFile()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Bravo.slnx")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new InvalidOperationException($"No directory above {AppContext.BaseDirectory} is the repository.");
        }

        return Path.Combine(directory.FullName, FilePath);
    }
}
