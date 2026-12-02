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

// src/Bravo.Api/openapi.json is committed, and the TypeScript client of the web UI is generated from it. These tests
// generate the OpenAPI document from the routes and fail when the file differs, so a change of the API and the
// change of the file are in the same commit.
//
// The document is not generated at build time with Microsoft.Extensions.ApiDescription.Server: that tool starts
// the entry point of the application, and the entry point of Bravo.exe first takes the single-instance mutex.
// https://learn.microsoft.com/aspnet/core/fundamentals/openapi/aspnetcore-openapi#generate-openapi-documents-at-build-time
public sealed class OpenApiDocumentTests
{
    private const string FilePath = "src/Bravo.Api/openapi.json";

    private const string UpdateCommand = "dotnet test --project tests/Bravo.Api.Tests -c Release --explicit only";

    [Fact]
    public async Task Document_ProducedFromTheRoutes_IsTheFileOfTheRepository()
    {
        var produced = await ProduceDocumentAsync();

        var file = await File.ReadAllTextAsync(FindFile(), TestContext.Current.CancellationToken);

        var difference = FindFirstDifference(Normalize(file), produced);
        Assert.True(
            difference is null,
            $"""
            The API no longer matches {FilePath}.
            {difference}
            If the change is wanted, write the file again and commit it:
              {UpdateCommand}
            """);
    }

    [Fact]
    public async Task Document_NoSchema_SaysThatAValueCanBeNull()
    {
        using var document = JsonDocument.Parse(await ProduceDocumentAsync());

        var nullable = Descendants(document.RootElement).Where(AllowsNull).Select(schema => schema.GetRawText());

        Assert.Empty(nullable);
    }

    // A description is the text of an XML documentation comment. ContractSchema.OnOneLine removes its line breaks.
    [Fact]
    public async Task Document_NoDescription_HasALineBreak()
    {
        using var document = JsonDocument.Parse(await ProduceDocumentAsync());

        var broken = Descendants(document.RootElement)
            .Where(element => element.TryGetProperty("description", out var description)
                && description.ValueKind == JsonValueKind.String
                && description.GetString()!.AsSpan().ContainsAny('\r', '\n'))
            .Select(element => element.GetRawText());

        Assert.Empty(broken);
    }

    [Fact]
    public async Task Document_EveryEnum_IsDescribedAsAString()
    {
        using var document = JsonDocument.Parse(await ProduceDocumentAsync());

        var enums = Descendants(document.RootElement).Where(element => element.TryGetProperty("enum", out _)).ToList();

        Assert.NotEmpty(enums);
        Assert.All(enums, schema => Assert.Equal("string", schema.GetProperty("type").GetString()));
    }

    [Fact]
    public async Task Document_EveryRoute_HasANameATagAndTheAnswersThatAnyRouteCanGive()
    {
        using var document = JsonDocument.Parse(await ProduceDocumentAsync());

        var operations = document.RootElement.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject())
            .Select(operation => operation.Value)
            .ToList();

        Assert.NotEmpty(operations);
        Assert.All(operations, operation =>
        {
            Assert.False(string.IsNullOrEmpty(operation.GetProperty("operationId").GetString()));
            Assert.NotEqual(0, operation.GetProperty("tags").GetArrayLength());
            Assert.True(HasProblemAnswer(operation, "401") && HasProblemAnswer(operation, "500"), operation.GetRawText());
        });
    }

    // The ProblemCode schema lists exactly the codes that the host can write. The generated TypeScript client has it
    // as a type, and the type check of the web UI requires a text for each code (web/model/problem-texts.ts).
    [Fact]
    public async Task Document_TheCodeOfAProblem_IsOneOfTheCodesThatTheHostCanWrite()
    {
        using var document = JsonDocument.Parse(await ProduceDocumentAsync());
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        string[] writable = [.. Enum.GetNames<ApiProblemCode>(), .. Enum.GetNames<ErrorCode>()];

        var listed = schemas.GetProperty("ProblemCode").GetProperty("enum").EnumerateArray().Select(code => code.GetString());
        var problems = schemas.EnumerateObject().Where(HasCode).ToList();

        Assert.Equal(writable, listed);
        Assert.Equal(["HttpValidationProblemDetails", "ProblemDetails"], problems.Select(problem => problem.Name).Order());
        Assert.All(problems, problem => Assert.Equal("#/components/schemas/ProblemCode", CodeReference(problem.Value)));
    }

    // No build error or warning reports a type of the API that is not public, whose validation rules then do not run
    // and whose descriptions are missing from the document.
    [Fact]
    public async Task Document_EveryTypeOfTheApiThatTravels_IsPublic()
    {
        using var document = JsonDocument.Parse(await ProduceDocumentAsync());
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var schemaNames = schemas.EnumerateObject().Select(schema => schema.Name).ToHashSet();

        var travelling = typeof(ApiOptions).Assembly.GetTypes().Where(type => schemaNames.Contains(type.Name)).ToList();

        Assert.NotEmpty(travelling);
        const string Reason = "validation and the OpenAPI descriptions are generated only for public types";
        Assert.All(travelling, type => Assert.True(type.IsPublic, $"{type.FullName} travels and is not public: {Reason}."));
    }

    // Not a test: it overwrites src/Bravo.Api/openapi.json with the generated document. It is an explicit test, so
    // it runs only with "--explicit only" (UpdateCommand) and is reported as skipped in every other run.
    [Fact(Explicit = true)]
    public async Task WriteTheFileOfTheRepository()
    {
        var produced = await ProduceDocumentAsync();

        await File.WriteAllTextAsync(FindFile(), produced, new UTF8Encoding(false), TestContext.Current.CancellationToken);
    }

    // Builds the API with AddApi and UseApi, as the application does, and adds the OpenAPI services, which the
    // application does not register.
    private static async Task<string> ProduceDocumentAsync()
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseTestServer();
        builder.Services.AddUseCasesOfTheTests();
        builder.Services.AddApi();
        builder.Services.AddApiContract();

        await using var app = builder.Build();
        app.UseApi();
        await app.StartAsync(TestContext.Current.CancellationToken);

        var provider = app.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>(
            ContractServiceCollectionExtensions.DocumentName);
        var document = await provider.GetOpenApiDocumentAsync(TestContext.Current.CancellationToken);
        var json = await document.SerializeAsJsonAsync(
            OpenApiSpecVersion.OpenApi3_1,
            TestContext.Current.CancellationToken);

        return Normalize(json) + "\n";
    }

    // The file has the line endings of the Git checkout, and the generated document those of the operating system.
    private static string Normalize(string text)
    {
        return text.ReplaceLineEndings("\n").TrimEnd('\n');
    }

    private static string? FindFirstDifference(string file, string produced)
    {
        var fileLines = file.Split('\n');
        var producedLines = produced.TrimEnd('\n').Split('\n');
        var line = Enumerable.Range(0, Math.Max(fileLines.Length, producedLines.Length))
            .Cast<int?>()
            .FirstOrDefault(index => LineAt(fileLines, index) != LineAt(producedLines, index));
        if (line is null)
        {
            return null;
        }

        return $"""
            First difference at line {line + 1}:
              file: {fileLines.ElementAtOrDefault(line.Value) ?? "(end)"}
              API:  {producedLines.ElementAtOrDefault(line.Value) ?? "(end)"}
            """;
    }

    private static string? LineAt(string[] lines, int? index)
    {
        return lines.ElementAtOrDefault(index!.Value);
    }

    // In JSON Schema the type keyword is one type name or an array of names, and null can also be an enum value.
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

    private static string? CodeReference(JsonElement problem)
    {
        return problem.GetProperty("properties").GetProperty(ProblemCodes.MemberName).GetProperty("$ref").GetString();
    }

    private static bool HasProblemAnswer(JsonElement operation, string status)
    {
        return operation.GetProperty("responses").TryGetProperty(status, out var response)
            && response.GetProperty("content").TryGetProperty("application/problem+json", out _);
    }

    // Returns every JSON object of the document, at any depth.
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
            throw new InvalidOperationException($"No folder above {AppContext.BaseDirectory} is the repository.");
        }

        return Path.Combine(directory.FullName, FilePath);
    }
}
