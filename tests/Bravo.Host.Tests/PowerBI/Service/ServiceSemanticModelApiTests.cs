using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Host.Tests.PowerBI.Service;

public sealed class ServiceSemanticModelApiTests : IAsyncLifetime
{
    private const string AccountPath = "/api/power-bi/service/account";
    private const string ModelId = "11111111-0000-0000-0000-000000000000";
    private const string ModelsPath = "/api/power-bi/service/semantic-models";
    private const string ProblemAddress = "https://docs.sqlbi.com/bravo/problems/power-bi/service/";

    private readonly FakeServiceAuthenticator _authenticator = new();
    private readonly FakeServiceEngineClient _engineClient = new();
    private readonly FakeServiceHandler _handler = new();
    private BravoHostFixture _fixture = null!;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _fixture = await BravoHostFixture.StartAsync(
            serviceAuthenticator: _authenticator,
            serviceEngineClient: _engineClient,
            serviceHandler: _handler);
        using var response = await SignInAsync("user@contoso.com");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
    }

    [Theory]
    [InlineData("GET", ModelsPath)]
    [InlineData("POST", $"{ModelsPath}/find")]
    [InlineData("POST", $"{ModelsPath}/{ModelId}/analyze")]
    [InlineData("POST", $"{ModelsPath}/{ModelId}/find-server-model")]
    public async Task Api_RequiresApiKey(string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        using var response = await _fixture.AnonymousClient.SendAsync(request, CancellationToken);

        await response.ReadProblemAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetSemanticModels_ReturnsModels()
    {
        _handler.SemanticModels =
        [
            new(ModelId, "Sales") { Stage = 2 },
            new("2", "Legacy") { OnPremConnectionString = "Data Source=secret-server" },
        ];

        using var response = await _fixture.Client.GetAsync(ModelsPath, CancellationToken);

        await AssertJsonAsync(
            """
            [
                {
                    "id": "11111111-0000-0000-0000-000000000000",
                    "name": "Sales",
                    "workspaceName": "Finance",
                    "owner": "Ada Rossi",
                    "endorsement": "certified",
                    "isExternallyHosted": false
                },
                {
                    "id": "2",
                    "name": "Legacy",
                    "workspaceName": "Finance",
                    "owner": "Ada Rossi",
                    "endorsement": "none",
                    "isExternallyHosted": true
                }
            ]
            """,
            response);
    }

    [Fact]
    public async Task FindSemanticModel_ReturnsModel()
    {
        using var response = await FindSemanticModelAsync("myorg", "Finance", "Sales");

        await AssertJsonAsync(
            """
            {
                "id": "11111111-0000-0000-0000-000000000000",
                "name": "Sales",
                "workspaceName": "Finance",
                "owner": "Ada Rossi",
                "endorsement": "none",
                "isExternallyHosted": false
            }
            """,
            response);
    }

    [Theory]
    [InlineData("myorg", "Unknown", "semantic-model-not-found")]
    [InlineData("fabrikam.com", "Sales", "other-organization")]
    public async Task FindSemanticModel_ReturnsProblem(string organization, string name, string code)
    {
        using var response = await FindSemanticModelAsync(organization, "Finance", name);

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal(ProblemAddress + code, problem.Type);
    }

    [Fact]
    public async Task FindServerModel_ReturnsModelOfDataset()
    {
        _handler.SemanticModels = [new(ModelId, "Legacy") { OnPremConnectionString = "Data Source=server" }];

        using var response = await FindServerModelAsync();

        await AssertJsonAsync("""{ "id": "11111111-0000-0000-0000-000000000000", "name": "Legacy" }""", response);
    }

    [Fact]
    public async Task GetSemanticModels_RetriesAfterTransientFailure()
    {
        var calls = 0;
        _handler.SemanticModelList = () => ++calls < 2
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : FakeServiceHandler.CreateResponse(Array.Empty<object>());

        using var response = await _fixture.Client.GetAsync(ModelsPath, CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task GetSemanticModels_GivesUpAfterThreeAttempts()
    {
        var calls = 0;
        _handler.SemanticModelList = () =>
        {
            calls++;

            throw new HttpRequestException(HttpRequestError.ConnectionError);
        };

        using var response = await _fixture.Client.GetAsync(ModelsPath, CancellationToken);

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal($"{ProblemAddress}not-connected", problem.Type);
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task SignIn_NeverRetriesUnsafeRequests()
    {
        var calls = 0;
        HttpResponseMessage CountCall()
        {
            calls++;

            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }

        _handler.Cluster = CountCall;
        using var cluster = await SignInAsync("other@contoso.com");
        Assert.Equal(1, calls);

        _handler.Discovery = CountCall;
        using var discovery = await SignInAsync("another@contoso.com");
        Assert.Equal(2, calls);
        foreach (var response in new[] { cluster, discovery })
        {
            var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
            Assert.Equal($"{ProblemAddress}service-unavailable", problem.Type);
        }
    }

    [Fact]
    public async Task Analyze_ReturnsModel()
    {
        using var response = await AnalyzeAsync();

        var content = await response.ReadJsonAsync();
        Assert.Equal("Sales", (string)content["name"]!);
        Assert.Equal("granted", (string)content["metadataAccess"]!);
        Assert.Equal("Sales", (string)content["model"]!["tables"]![0]!["name"]!);
        Assert.Empty(content["tables"]!.AsArray());
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public async Task Analyze_ReportsReadOnlyEndpoint(int xmlaSettings, bool isReadOnly)
    {
        _handler.SemanticModels =
        [
            new(ModelId, "Sales")
            {
                XmlaEndpointSettings = xmlaSettings,
            },
        ];

        using var response = await AnalyzeAsync();

        var content = await response.ReadJsonAsync();
        Assert.Equal(isReadOnly, (bool)content["model"]!["isReadOnly"]!);
    }

    [Fact]
    public async Task Analyze_ReturnsTablesWithoutAccessToDefinition()
    {
        using var response = await AnalyzeAsync(_handler.SemanticModels[1].Id);

        await AssertJsonAsync(
            """
            {
                "name": "Budget",
                "metadataAccess": "xmlaNotSupported",
                "tables": [
                    { "name": "Sales", "rowCount": 12527442, "isDateTable": false, "hasColumns": true },
                    { "name": "Date", "rowCount": 4018, "isDateTable": true, "hasColumns": true },
                    { "name": "Empty", "rowCount": 0, "isDateTable": false, "hasColumns": false }
                ]
            }
            """,
            response);
    }

    [Fact]
    public async Task Analyze_ReturnsXmlaError()
    {
        _engineClient.VpaxContent = ServiceErrors.XmlaRefused(new InvalidOperationException("The cause."));

        using var response = await AnalyzeAsync();

        var content = await response.ReadJsonAsync();
        Assert.Equal("xmlaRefused", (string)content["metadataAccess"]!);
        Assert.Equal(3, content["tables"]!.AsArray().Count);
        Assert.Equal($"{ProblemAddress}xmla-refused", (string)content["problem"]!["type"]!);
        Assert.Equal("The cause.", (string)content["problem"]!["detail"]!);
    }

    [Fact]
    public async Task Analyze_ReportsDeletedModel()
    {
        using var response = await AnalyzeAsync("3");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal($"{ProblemAddress}semantic-model-not-found", problem.Type);
        Assert.Contains("exception", problem.Extensions);
    }

    [Fact]
    public async Task Analyze_StopsWhenRequestIsAborted()
    {
        _engineClient.IsWorking = true;
        using var requestCancellation = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
        var response = AnalyzeAsync(cancellationToken: requestCancellation.Token);
        await _engineClient.Started.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken);

        await requestCancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => response);
        await _engineClient.Canceled.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken);
    }

    [Fact]
    public async Task Analyze_PreventsSignOutUntilItEnds()
    {
        _engineClient.IsWorking = true;
        var analysis = AnalyzeAsync();
        await _engineClient.Started.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken);

        using var refused = await _fixture.Client.DeleteAsync(AccountPath, CancellationToken);
        _engineClient.IsWorking = false;
        using var response = await analysis;
        using var accepted = await _fixture.Client.DeleteAsync(AccountPath, CancellationToken);

        var problem = await refused.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal($"{ProblemAddress}operation-in-progress", problem.Type);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
    }

    [Fact]
    public async Task Api_NeverReturnsTokensOrConnectionStrings()
    {
        _handler.SemanticModels = [new(ModelId, "Legacy") { OnPremConnectionString = "Data Source=secret-server" }];

        using var list = await _fixture.Client.GetAsync(ModelsPath, CancellationToken);
        using var serverModel = await FindServerModelAsync();
        using var content = await _fixture.Client.PostAsync(
            $"/api/analysis-services/models/{ModelId}/analyze",
            content: null,
            CancellationToken);
        _handler.SemanticModelList = () => new HttpResponseMessage(HttpStatusCode.Unauthorized);
        using var refusal = await _fixture.Client.GetAsync(ModelsPath, CancellationToken);

        Assert.Equal(HttpStatusCode.OK, content.StatusCode);
        foreach (var response in new[] { list, serverModel, content, refusal })
        {
            var body = await response.Content.ReadAsStringAsync(CancellationToken);
            Assert.DoesNotContain("token-of-", body);
            Assert.DoesNotContain("Bearer", body);
            Assert.DoesNotContain("secret-server", body);
        }
    }

    private static async Task AssertJsonAsync(string expected, HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync(CancellationToken);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(json)), json);
    }

    private Task<HttpResponseMessage> SignInAsync(string email)
    {
        return _fixture.Client.PostAsJsonAsync(
            $"{AccountPath}/sign-in",
            new { email, cloudName = "GlobalCloud" },
            CancellationToken);
    }

    private Task<HttpResponseMessage> FindSemanticModelAsync(string organization, string workspaceName, string name)
    {
        return _fixture.Client.PostAsJsonAsync(
            $"{ModelsPath}/find",
            new { organization, workspaceName, name },
            CancellationToken);
    }

    private Task<HttpResponseMessage> FindServerModelAsync()
    {
        return _fixture.Client.PostAsync($"{ModelsPath}/{ModelId}/find-server-model", null, CancellationToken);
    }

    private Task<HttpResponseMessage> AnalyzeAsync(string id = ModelId, CancellationToken? cancellationToken = null)
    {
        return _fixture.Client.PostAsync($"{ModelsPath}/{id}/analyze", null, cancellationToken ?? CancellationToken);
    }
}
