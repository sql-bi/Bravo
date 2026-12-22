using System;
using System.IO;
using System.IO.Packaging;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Core.Features.AnalyzeModel;
using Bravo.Core.Tests.Features.AnalyzeModel;
using Bravo.Host.Features.AnalyzeModel;
using Dax.Vpax.Tools;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace Bravo.Host.Tests.Features.AnalyzeModel;

public sealed class AnalyzeModelApiTests(BravoHostFixture fixture)
{
    private const string InvalidVpaxFileType = "https://docs.sqlbi.com/bravo/problems/analyze-model/invalid-vpax-file";

    private readonly BravoHostFixture _fixture = fixture;

    [Fact]
    public async Task AnalyzeVpax_ReturnsModelInFile()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var file = TemporaryVpaxFile.Create(CreateDaxModel());
        using var content = CreateContent(File.ReadAllBytes(file.Path));

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // The web UI reads a response as JSON only when its content type starts with "application/json;".
        Assert.Equal("application/json; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        var model = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var expected = JsonNode.Parse("""
            {
              "totalSize": 4000,
              "columnCount": 2,
              "unreferencedColumnCount": 1,
              "tables": [
                {
                  "name": "Sales",
                  "rowCount": 1000,
                  "columns": [
                    {
                      "name": "Amount",
                      "dataType": "decimal",
                      "cardinality": 500,
                      "totalSize": 3000,
                      "weight": 0.75,
                      "isReferenced": true
                    },
                    {
                      "name": "Order Date",
                      "dataType": "dateTime",
                      "cardinality": 365,
                      "totalSize": 1000,
                      "weight": 0.25,
                      "isReferenced": false
                    }
                  ]
                }
              ]
            }
            """);
        Assert.True(JsonNode.DeepEquals(expected, model), model?.ToJsonString());
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForFileThatIsNotVpax()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var bytes = Encoding.UTF8.GetBytes("This isn't a VPAX file.");
        using var content = CreateContent(bytes);

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
        Assert.NotNull(problem);
        Assert.Equal((int)HttpStatusCode.BadRequest, problem.Status);
        Assert.Equal(InvalidVpaxFileType, problem.Type);
        Assert.Equal("The file isn't a valid VPAX file.", problem.Title);
        Assert.Equal(GetLibraryMessage(bytes), problem.Detail);
        Assert.Contains("traceId", problem.Extensions);
        var exception = Assert.IsType<JsonElement>(problem.Extensions["exception"]);
        Assert.Equal(typeof(AnalyzeModelException).ToString(), exception.GetProperty("type").GetString());
        Assert.Contains(typeof(FileFormatException).ToString(), exception.GetProperty("stackTrace").GetString());
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForFileTooShortToBeVpax()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        // The stream of an uploaded file fails in its own way when the ZIP reader looks for the end of a file this
        // short, so only a request can test it.
        using var content = CreateContent(Encoding.UTF8.GetBytes("Too short"));

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
        Assert.NotNull(problem);
        Assert.Equal(InvalidVpaxFileType, problem.Type);
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForPackageWithoutModel()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var content = CreateContent(CreatePackageWithoutModel());

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
        Assert.NotNull(problem);
        Assert.Equal(InvalidVpaxFileType, problem.Type);
        // No library exception is behind this problem, so the detail is the message of the feature's own exception.
        Assert.Equal("The file doesn't contain a VertiPaq Analyzer model.", problem.Detail);
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForFormWithoutFile()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var content = new MultipartFormDataContent
        {
            { new StringContent("Model.vpax"), "name" },
        };

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForRequestThatIsNotForm()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var content = new StringContent("This isn't a form.");

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task AnalyzeVpax_LetsFileOfMaxSizeThrough()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        // The file is larger than Kestrel's default limit for a request (30,000,000 bytes), and the form adds to it.
        using var content = CreateContent(new byte[AnalyzeModelEndpointRouteBuilderExtensions.MaxVpaxFileSize]);

        using var response = await _fixture.Client.PostAsync("/api/vpax/analyze", content, cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
        Assert.NotNull(problem);
        Assert.Equal(InvalidVpaxFileType, problem.Type);
    }

    [Fact]
    public async Task AnalyzeVpax_ReturnsProblemForRequestOverSizeLimit()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/vpax/analyze")
        {
            Content = CreateContent(new byte[AnalyzeModelEndpointRouteBuilderExtensions.MaxRequestSize + 1]),
        };
        // The host refuses the request as soon as it reads its length, so the client never sends the body.
        request.Headers.ExpectContinue = true;

        using var response = await _fixture.Client.SendAsync(request, cancellationToken);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
        Assert.NotNull(problem);
        Assert.Equal((int)HttpStatusCode.RequestEntityTooLarge, problem.Status);
        Assert.DoesNotContain("exception", problem.Extensions);
    }

    [Fact]
    public async Task AnalyzeVpax_RefusesRequestWithoutApiKey()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var file = TemporaryVpaxFile.Create(CreateDaxModel());
        using var content = CreateContent(File.ReadAllBytes(file.Path));

        using var response = await _fixture.AnonymousClient.PostAsync("/api/vpax/analyze", content, cancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.ToString());
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    private static Dax.Metadata.Model CreateDaxModel()
    {
        var daxModel = new Dax.Metadata.Model();
        var daxTable = new Dax.Metadata.Table(daxModel)
        {
            TableName = new Dax.Metadata.DaxName("Sales"),
            RowsCount = 1000,
        };
        daxTable.Columns.Add(new Dax.Metadata.Column(daxTable)
        {
            ColumnName = new Dax.Metadata.DaxName("Amount"),
            DataType = "Decimal",
            ColumnCardinality = 500,
            DictionarySize = 3000,
            IsReferenced = true,
        });
        daxTable.Columns.Add(new Dax.Metadata.Column(daxTable)
        {
            ColumnName = new Dax.Metadata.DaxName("Order Date"),
            DataType = "DateTime",
            ColumnCardinality = 365,
            DictionarySize = 1000,
        });
        daxModel.Tables.Add(daxTable);

        return daxModel;
    }

    private static MultipartFormDataContent CreateContent(byte[] file)
    {
        return new MultipartFormDataContent
        {
            { new ByteArrayContent(file), "file", "Model.vpax" },
        };
    }

    private static byte[] CreatePackageWithoutModel()
    {
        using var stream = new MemoryStream();
        using (var package = Package.Open(stream, FileMode.Create))
        {
            package.CreatePart(new Uri("/Readme.txt", UriKind.Relative), "text/plain");
        }

        return stream.ToArray();
    }

    private static string GetLibraryMessage(byte[] file)
    {
        using var stream = new MemoryStream(file);
        var exception = Assert.Throws<FileFormatException>(() => VpaxTools.ImportVpax(stream, importDatabase: false));

        return exception.Message;
    }
}
