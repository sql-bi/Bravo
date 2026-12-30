using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Dax.Formatter.Models;
using Xunit;

namespace Bravo.Host.Tests.Features.FormatDax;

public sealed class FormatDaxApiTests : IAsyncLifetime
{
    private const string FormatPath = "/api/dax/format";
    private const string MeasuresPath = "/api/power-bi/desktop/reports/1000-50000/measures";
    private const string SemanticModelMeasuresPath =
        "/api/power-bi/service/semantic-models/11111111-0000-0000-0000-000000000000/measures";
    private const string UpdateId = "33333333-0000-0000-0000-000000000000";

    private readonly FakeDaxFormatterClient _client = new();
    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeServiceEngineClient _serviceEngineClient = new();
    private BravoHostFixture _fixture = null!;

    public async ValueTask InitializeAsync()
    {
        _fixture = await BravoHostFixture.StartAsync(
            instanceDiscovery: new FakeDesktopInstanceDiscovery(new DesktopInstance(100, 1000, 50000, "Sales")),
            engineClient: _engineClient,
            daxFormatterClient: _client,
            serviceAuthenticator: new FakeServiceAuthenticator(),
            serviceEngineClient: _serviceEngineClient);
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

    [Fact]
    public async Task UpdateMeasures_WritesExpressionsAndReturnsBrokenMeasures()
    {
        _engineClient.UpdateErrors = new Dictionary<string, string>
        {
            ["Average Amount"] = "Column 'Amount' cannot be found.",
        };
        var request = JsonNode.Parse("""
            {
              "id": "33333333-0000-0000-0000-000000000000",
              "measures": [
                {
                  "tableName": "Sales",
                  "name": "Total Amount",
                  "expression": "SUM(Sales[Amount])",
                  "formattedExpression": "SUM ( Sales[Amount] )"
                },
                {
                  "tableName": "Sales",
                  "name": "Average Amount",
                  "expression": "AVERAGE ( Sales[Amount] )",
                  "formattedExpression": "AVERAGE ( Sales[Amount] )"
                }
              ],
              "lineBreakStyle": "newLine"
            }
            """);

        using var response = await PatchAsync(_fixture.Client, request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var expected = JsonNode.Parse("""
            [
              {
                "tableName": "Sales",
                "name": "Average Amount",
                "error": "Column 'Amount' cannot be found."
              }
            ]
            """);
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(content)), content);
        Assert.Equal(
            ["\nSUM ( Sales[Amount] )", "\nAVERAGE ( Sales[Amount] )", "TOTALYTD([Total Amount],Sales[Order Date])"],
            GetExpressions());
        Assert.Empty(_client.Requests);
    }

    [Fact]
    public async Task UpdateMeasures_ReturnsNamesOfChangedMeasures()
    {
        _engineClient.Measures["Total Amount"].Expression = "1";

        using var response = await PatchAsync(_fixture.Client, CreateUpdate());

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/format-dax/measures-changed", problem.Type);
        Assert.Equal("'Sales'[Total Amount]", problem.Detail);
        Assert.Equal("1", GetExpressions().First());
    }

    [Fact]
    public async Task UpdateMeasures_ReturnsWhyEngineRefusesChanges()
    {
        _engineClient.UpdateFailure = DesktopReportErrors.UpdateFailed(new InvalidOperationException("No."));

        using var response = await PatchAsync(_fixture.Client, CreateUpdate());

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/power-bi/desktop/update-failed", problem.Type);
        Assert.Equal("No.", problem.Detail);
    }

    [Fact]
    public async Task UpdateMeasures_HasNoSizeLimit()
    {
        var request = CreateUpdate();
        // More than ASP.NET Core accepts by default.
        request["measures"]![0]!["formattedExpression"] = new string('1', 31_000_000);

        using var response = await PatchAsync(_fixture.Client, request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("newName")]
    [InlineData("formatString")]
    public async Task UpdateMeasures_RefusesOtherChanges(string property)
    {
        var request = CreateUpdate();
        request["measures"]![0]![property] = "Something";

        using var response = await PatchAsync(_fixture.Client, request);

        await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.False(_engineClient.UpdateStarted.IsCompleted);
    }

    [Fact]
    public async Task UpdateMeasures_WritesToSemanticModel()
    {
        await _fixture.SignInAsync();

        using var response = await PatchAsync(_fixture.Client, CreateUpdate(), SemanticModelMeasuresPath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("SUM ( Sales[Amount] )", _serviceEngineClient.Measures["Total Amount"].Expression);
    }

    [Theory]
    [InlineData(MeasuresPath)]
    [InlineData(SemanticModelMeasuresPath)]
    public async Task CancelUpdate_DiscardsChanges(string path)
    {
        await _fixture.SignInAsync();
        FakeEngineClient engineClient = path == MeasuresPath ? _engineClient : _serviceEngineClient;
        engineClient.IsRefreshing = true;
        var update = PatchAsync(_fixture.Client, CreateUpdate(), path);
        await engineClient.UpdateStarted.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        using var cancellation = await CancelAsync(_fixture.Client);
        using var response = await update;

        Assert.Equal(HttpStatusCode.NoContent, cancellation.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("SUM(Sales[Amount])", engineClient.Measures["Total Amount"].Expression);
    }

    [Fact]
    public async Task CancelUpdate_KeepsChangesThatEngineHasAccepted()
    {
        _engineClient.IsRefreshing = true;
        _engineClient.IgnoresUpdateCancellation = true;
        var update = PatchAsync(_fixture.Client, CreateUpdate());
        await _engineClient.UpdateStarted.WaitAsync(
            TimeSpan.FromSeconds(10),
            TestContext.Current.CancellationToken);

        using var cancellation = await CancelAsync(_fixture.Client);
        Assert.True(_engineClient.UpdateCanceled.IsCompleted);
        Assert.False(update.IsCompleted);
        _engineClient.IsRefreshing = false;
        using var response = await update;

        // The page has to know that the measures have changed.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("SUM ( Sales[Amount] )", GetExpressions().First());
    }

    [Fact]
    public async Task CancelUpdate_WorksBeforeUpdateArrives()
    {
        using var cancellation = await CancelAsync(_fixture.Client);

        _engineClient.IsRefreshing = true;
        using var response = await PatchAsync(_fixture.Client, CreateUpdate());

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("SUM(Sales[Amount])", GetExpressions().First());
    }

    [Fact]
    public async Task CancelUpdate_LeavesOtherUpdatesAlone()
    {
        using var cancellation = await CancelAsync(_fixture.Client);
        var request = CreateUpdate();
        request["id"] = Guid.NewGuid();

        using var response = await PatchAsync(_fixture.Client, request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task CancelUpdate_RequiresApiKey()
    {
        using var response = await CancelAsync(_fixture.AnonymousClient);

        await response.ReadProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UpdateMeasures_StopsWhenRequestIsAborted()
    {
        _engineClient.IsRefreshing = true;
        using var cancellation = new CancellationTokenSource();
        var response = _fixture.Client.PatchAsJsonAsync(MeasuresPath, CreateUpdate(), cancellation.Token);
        await _engineClient.UpdateStarted.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => response);
        await _engineClient.UpdateCanceled.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal("SUM(Sales[Amount])", GetExpressions().First());
    }

    [Fact]
    public async Task UpdateMeasures_RefusesRequestWithoutApiKey()
    {
        using var response = await PatchAsync(_fixture.AnonymousClient, CreateUpdate());

        await response.ReadProblemAsync(HttpStatusCode.Unauthorized);
        Assert.False(_engineClient.UpdateStarted.IsCompleted);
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

    private static JsonObject CreateUpdate()
    {
        return new JsonObject
        {
            ["id"] = UpdateId,
            ["measures"] = new JsonArray(new JsonObject
            {
                ["tableName"] = "Sales",
                ["name"] = "Total Amount",
                ["expression"] = "SUM(Sales[Amount])",
                ["formattedExpression"] = "SUM ( Sales[Amount] )",
            }),
            ["lineBreakStyle"] = "sameLine",
        };
    }

    private IEnumerable<string> GetExpressions()
    {
        return _engineClient.Measures.Select(measure => measure.Expression);
    }

    private static Task<HttpResponseMessage> CancelAsync(HttpClient client)
    {
        return client.PostAsync(
            $"/api/measure-updates/{UpdateId}/cancel",
            content: null,
            TestContext.Current.CancellationToken);
    }

    private static Task<HttpResponseMessage> PatchAsync(
        HttpClient client,
        JsonNode? request,
        string path = MeasuresPath)
    {
        return client.PatchAsJsonAsync(path, request, TestContext.Current.CancellationToken);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, JsonNode? request)
    {
        return client.PostAsJsonAsync(FormatPath, request, TestContext.Current.CancellationToken);
    }
}
