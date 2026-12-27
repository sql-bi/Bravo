using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Tests.Shared;
using Dax.Formatter.Models;
using Xunit;

namespace Bravo.Host.Tests.Features.FormatDax;

public sealed class FormatDaxApiTests : IAsyncLifetime
{
    private const string FormatPath = "/api/dax/format";

    private readonly FakeDaxFormatterClient _client = new();
    private BravoHostFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        _fixture = await BravoHostFixture.StartAsync(daxFormatterClient: _client);
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    [Fact]
    public async Task Format_ReturnsResultsInOrder()
    {
        var request = JsonNode.Parse("""
            {
              "expressions": ["SUM(Sales[Amount])", "1 *"],
              "options": {
                "useShortLines": true,
                "skipSpaceAfterFunctions": true,
                "listSeparator": ";",
                "decimalSeparator": ","
              },
              "source": {
                "compatibilityLevel": 1702,
                "serverName": "localhost:50000",
                "serverVersion": "17.0.103.16",
                "serverEdition": "Enterprise64",
                "serverMode": "SharePoint",
                "serverLocation": "OnPremise",
                "databaseName": "Contoso"
              }
            }
            """);

        using var response = await PostAsync(_fixture.Client, request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var expected = JsonNode.Parse("""
            [
              {
                "expression": "SUM ( Sales[Amount] )",
                "errors": []
              },
              {
                "expression": "1 *",
                "errors": [
                  {
                    "line": 0,
                    "column": 3,
                    "message": "syntax error, expression expected"
                  }
                ]
              }
            ]
            """);
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(content)), content);
        var sentRequest = Assert.Single(_client.Requests);
        Assert.Equal(DaxFormatterLineStyle.ShortLine, sentRequest.MaxLineLength);
        Assert.Equal(DaxFormatterSpacingStyle.NoSpaceAfterFunction, sentRequest.SkipSpaceAfterFunctionName);
        Assert.Equal(';', sentRequest.ListSeparator);
        Assert.Equal(',', sentRequest.DecimalSeparator);
        Assert.Equal("17.0.103.16", sentRequest.ServerVersion);
        Assert.Equal("1702", sentRequest.DatabaseCompatibilityLevel);
    }

    [Fact]
    public async Task Format_AcceptsSourceOfVpaxFile()
    {
        using var response = await PostAsync(_fixture.Client, CreateRequest());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(Assert.Single(_client.Requests).ServerVersion);
    }

    [Fact]
    public async Task Format_RefusesNamesOfMeasures()
    {
        var request = CreateRequest();
        request["measures"] = new JsonArray("Total Amount");

        using var response = await PostAsync(_fixture.Client, request);

        await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Empty(_client.Requests);
    }

    [Fact]
    public async Task Format_ReturnsWhyServiceCannotBeUsed()
    {
        _client.Exception = new HttpRequestException(HttpRequestError.ConnectionError, "No such host is known.");

        using var response = await PostAsync(_fixture.Client, CreateRequest());

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/format-dax/not-connected", problem.Type);
        Assert.Equal("No such host is known.", problem.Detail);
        Assert.Contains("exception", problem.Extensions);
    }

    [Fact]
    public async Task Format_RefusesRequestWithoutApiKey()
    {
        using var response = await PostAsync(_fixture.AnonymousClient, CreateRequest());

        await response.ReadProblemAsync(HttpStatusCode.Unauthorized);
        Assert.Empty(_client.Requests);
    }

    /// <summary>
    /// Creates a request for a VPAX file, whose source can lack everything but the compatibility level.
    /// </summary>
    private static JsonObject CreateRequest()
    {
        return new JsonObject
        {
            ["expressions"] = new JsonArray("1"),
            ["options"] = new JsonObject
            {
                ["useShortLines"] = false,
                ["skipSpaceAfterFunctions"] = false,
                ["listSeparator"] = ",",
                ["decimalSeparator"] = ".",
            },
            ["source"] = new JsonObject
            {
                ["compatibilityLevel"] = 1600,
            },
        };
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, JsonNode? request)
    {
        return client.PostAsJsonAsync(FormatPath, request, TestContext.Current.CancellationToken);
    }
}
