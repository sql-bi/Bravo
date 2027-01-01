using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Service;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceClientTests : IDisposable
{
    private const string Email = "user@contoso.com";

    private static readonly Uri s_clusterAddress = new("https://cluster.example/");
    private static readonly ServiceToken s_token = CreateToken(FakeServiceHandler.CreateCloud("GlobalCloud"));

    private readonly ServiceClient _client;
    private readonly FakeServiceHandler _handler = new();
    private readonly HttpClient _httpClient;

    public ServiceClientTests()
    {
        _httpClient = new HttpClient(_handler);
        _client = new ServiceClient(_httpClient, ApplicationPolicies.None);
    }

    /// <summary>
    /// Gets the failures that a request can have, each with the code of the error that <see cref="ServiceClient"/>
    /// returns.
    /// </summary>
    public static TheoryData<Func<HttpResponseMessage>, string> Failures => new()
    {
        { () => throw new HttpRequestException(HttpRequestError.NameResolutionError), "not-connected" },
        { () => throw new HttpRequestException(HttpRequestError.SecureConnectionError), "not-connected" },
        {
            () => throw new HttpRequestException(
                HttpRequestError.ProxyTunnelError,
                statusCode: HttpStatusCode.ProxyAuthenticationRequired),
            "proxy-authentication-required"
        },
        { () => new(HttpStatusCode.ProxyAuthenticationRequired), "proxy-authentication-required" },
        { () => throw new TaskCanceledException("Timeout", new TimeoutException()), "not-responding" },
        { () => new(HttpStatusCode.Unauthorized), "access-denied" },
        { () => new(HttpStatusCode.Forbidden), "access-denied" },
        { () => new(HttpStatusCode.TooManyRequests), "service-unavailable" },
        { () => new(HttpStatusCode.InternalServerError), "service-unavailable" },
        { () => CreateResponse("<html>Sign in to the Wi-Fi</html>"), "unexpected-response" },
        { () => CreateResponse("null"), "unexpected-response" },
        { () => CreateResponseWithUnknownCharacterSet(HttpStatusCode.OK), "unexpected-response" },
        { () => CreateResponseWithUnknownCharacterSet(HttpStatusCode.Forbidden), "access-denied" },
    };

    public void Dispose()
    {
        _httpClient.Dispose();
    }

    [Fact]
    public async Task DiscoverClouds_ReturnsWhatBravoNeedsToSignIn()
    {
        var clouds = await _client.DiscoverCloudsAsync("first+last@contoso.com", CancellationToken.None);

        var expected = new ServiceCloud(
            "GlobalCloud",
            new Uri("https://sign-in.example/organizations"),
            "desktop-app",
            new Uri("https://globalcloud.example"),
            "https://resource.example/api");
        Assert.Equal([expected], clouds.Value);
        var request = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(
            "https://api.powerbi.com/powerbi/globalservice/v202408/environments/discover"
                + "?user=first%2Blast%40contoso.com",
            request.Address.AbsoluteUri);
        Assert.Null(request.Authorization);
    }

    [Fact]
    public async Task DiscoverClouds_DescribesCloudsAndHidesInternalOnes()
    {
        _handler.Clouds =
        [
            "GlobalCloud", "ChinaCloud", "USGovCloud", "USGovDoDL4Cloud", "USGovDoDL5Cloud", "GermanyCloud",
            "OneBox", "DAILY", "Int3", "PpeCloud", "DXT", "ppecloud",
        ];

        var clouds = await _client.DiscoverCloudsAsync(Email, CancellationToken.None);

        string[] expected =
        [
            "Power BI",
            "Power BI operated by 21Vianet in China",
            "Power BI for US Government",
            "Power BI for US Government (L4)",
            "Power BI for US Government (L5)",
            "GermanyCloud",
        ];
        Assert.Equal(expected, clouds.Value.Select(cloud => cloud.Description));
    }

    [Fact]
    public async Task DiscoverClouds_TriesOldVersionBeforeReportingUnknownAccount()
    {
        var clouds = await _client.DiscoverCloudsAsync("unknown@contoso.com", CancellationToken.None);

        Assert.Equal("power-bi/service/account-not-found", clouds.Error?.Code);
        Assert.Equal(
            ["v202408", "v202003"],
            _handler.Requests.Select(request => request.Address.Segments[3].TrimEnd('/')));
    }

    [Theory]
    [InlineData("""{ "environments": [] }""")]
    [InlineData("""{ "environments": null }""")]
    [InlineData("{}")]
    public async Task DiscoverClouds_ReportsUnknownAccountWithoutClouds(string json)
    {
        _handler.Discovery = () => CreateResponse(json);

        var clouds = await _client.DiscoverCloudsAsync(Email, CancellationToken.None);

        Assert.Equal("power-bi/service/account-not-found", clouds.Error?.Code);
    }

    [Fact]
    public async Task DiscoverClouds_AsksAddressOfOrganization()
    {
        var policies = new ApplicationPolicies
        {
            PowerBIDiscoveryAddress = new Uri("https://api.powerbigov.us/"),
        };
        var client = new ServiceClient(_httpClient, policies);

        await client.DiscoverCloudsAsync(Email, CancellationToken.None);

        Assert.Equal("api.powerbigov.us", Assert.Single(_handler.Requests).Address.Host);
    }

    [Fact]
    public async Task DiscoverClouds_SendsNothingIfAddressOfOrganizationIsWrong()
    {
        var error = PolicyErrors.InvalidDiscoveryAddress("HKEY_LOCAL_MACHINE", "api.powerbigov.us");
        var policies = new ApplicationPolicies
        {
            PowerBIDiscoveryAddress = error,
        };
        var client = new ServiceClient(_httpClient, policies);

        var clouds = await client.DiscoverCloudsAsync(Email, CancellationToken.None);

        Assert.Equal(error, clouds.Error);
        Assert.Empty(_handler.Requests);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task DiscoverClouds_ReturnsReasonOfFailure(Func<HttpResponseMessage> discovery, string code)
    {
        _handler.Discovery = discovery;

        var clouds = await _client.DiscoverCloudsAsync(Email, CancellationToken.None);

        Assert.Equal($"power-bi/service/{code}", clouds.Error?.Code);
    }

    [Theory]
    [InlineData("""{ "environments": [{ "cloudName": "GlobalCloud" }] }""")]
    [InlineData("""{ "environments": [{ "clients": [], "services": [] }] }""")]
    public async Task DiscoverClouds_ReportsIncompleteCloud(string json)
    {
        _handler.Discovery = () => CreateResponse(json);

        var clouds = await _client.DiscoverCloudsAsync(Email, CancellationToken.None);

        Assert.Equal("power-bi/service/unexpected-response", clouds.Error?.Code);
    }

    [Fact]
    public async Task DiscoverClouds_NeverPutsEmailInError()
    {
        _handler.Discovery = () => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        var clouds = await _client.DiscoverCloudsAsync(Email, CancellationToken.None);

        Assert.Contains("POST /powerbi/globalservice/v202408/environments/discover", clouds.Error?.Detail);
        Assert.DoesNotContain("contoso", clouds.Error?.Exception?.ToString());
    }

    [Fact]
    public async Task GetClusterAddress_SendsTokenToCloudOfAccount()
    {
        _handler.Clouds = ["GlobalCloud", "USGovCloud"];
        var clouds = await _client.DiscoverCloudsAsync(Email, CancellationToken.None);

        var address = await _client.GetClusterAddressAsync(CreateToken(clouds.Value[1]), CancellationToken.None);

        Assert.Equal(new Uri("https://cluster.example/"), address.Value);
        var request = _handler.Requests[^1];
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal(
            "https://usgovcloud.example/spglobalservice/GetOrInsertClusterUrisByTenantlocation",
            request.Address.AbsoluteUri);
        Assert.Equal("Bearer token", request.Authorization);
    }

    [Fact]
    public async Task DiscoverClouds_NeverSendsTokenOfEarlierCall()
    {
        var clouds = await _client.DiscoverCloudsAsync(Email, CancellationToken.None);
        await _client.GetClusterAddressAsync(CreateToken(clouds.Value[0]), CancellationToken.None);

        await _client.DiscoverCloudsAsync("other@contoso.com", CancellationToken.None);

        Assert.Null(_handler.Requests[^1].Authorization);
    }

    [Theory]
    [InlineData("http://sign-in.example/organizations", "https://globalcloud.example")]
    [InlineData("https://sign-in.example/organizations", "http://globalcloud.example")]
    [InlineData("https://sign-in.example/organizations", "globalcloud.example")]
    public async Task DiscoverClouds_RefusesInsecureAddress(string signInAddress, string backendAddress)
    {
        _handler.Discovery = () => CreateResponse(
            $$"""
            {
                "environments": [{
                    "cloudName": "GlobalCloud",
                    "clients": [{ "name": "powerbi-desktop", "appId": "desktop-app" }],
                    "services": [
                        { "name": "aad-organizations", "endpoint": "{{signInAddress}}" },
                        {
                            "name": "powerbi-backend",
                            "endpoint": "{{backendAddress}}",
                            "resourceId": "https://resource.example/api"
                        }
                    ]
                }]
            }
            """);

        var clouds = await _client.DiscoverCloudsAsync(Email, CancellationToken.None);

        Assert.Equal("power-bi/service/unexpected-response", clouds.Error?.Code);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "FixedClusterUri": null }""")]
    [InlineData("""{ "FixedClusterUri": "http://cluster.example" }""")]
    [InlineData("""{ "FixedClusterUri": "cluster.example" }""")]
    public async Task GetClusterAddress_RefusesMissingOrInsecureAddress(string json)
    {
        _handler.Cluster = () => CreateResponse(json);
        var clouds = await _client.DiscoverCloudsAsync(Email, CancellationToken.None);

        var address = await _client.GetClusterAddressAsync(CreateToken(clouds.Value[0]), CancellationToken.None);

        Assert.Equal("power-bi/service/unexpected-response", address.Error?.Code);
    }

    [Fact]
    public async Task GetPhoto_ReturnsPhotoOfAccount()
    {
        var clouds = await _client.DiscoverCloudsAsync(Email, CancellationToken.None);
        var token = CreateToken(clouds.Value[0], "a+b&c@contoso.com");

        var photo = await _client.GetPhotoAsync(token, CancellationToken.None);

        Assert.Equal("image/gif", photo?.ContentType);
        Assert.Equal(FakeServiceHandler.PhotoData, photo?.Data);
        Assert.Equal(
            "https://globalcloud.example/powerbi/version/201606/resource/userPhoto/?userId=a%2Bb%26c%40contoso.com",
            _handler.Requests[^1].Address.AbsoluteUri);
        Assert.Equal("Bearer token", _handler.Requests[^1].Authorization);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task GetPhoto_ReturnsNullForAnyFailure(Func<HttpResponseMessage> photoResponse, string code)
    {
        Assert.NotEmpty(code);
        _handler.Photo = photoResponse;
        var clouds = await _client.DiscoverCloudsAsync(Email, CancellationToken.None);

        var photo = await _client.GetPhotoAsync(CreateToken(clouds.Value[0]), CancellationToken.None);

        Assert.Null(photo);
    }

    [Fact]
    public async Task GetSemanticModels_ReturnsModelsOfCluster()
    {
        _handler.SemanticModels =
        [
            new("1", "R&D <b>") { Stage = 2 },
            new("2", "Budget") { WorkspaceName = "Marketing", Stage = 1 },
            new("3", "Legacy") { OnPremConnectionString = "Data Source=server;Initial Catalog=Legacy", Stage = 4 },
        ];

        var models = await GetSemanticModelsAsync();

        ServiceSemanticModel[] expected =
        [
            new("1", "R&D <b>", "Finance", "Ada Rossi", ServiceEndorsement.Certified, ServerConnectionString: null),
            new("2", "Budget", "Marketing", "Ada Rossi", ServiceEndorsement.Promoted, ServerConnectionString: null),
            new(
                "3",
                "Legacy",
                "Finance",
                "Ada Rossi",
                ServiceEndorsement.None,
                "Data Source=server;Initial Catalog=Legacy"),
        ];
        Assert.Equal(expected, models.Value);
        var request = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://cluster.example/metadata/v202303/gallery/sharedDatasets", request.Address.AbsoluteUri);
        Assert.Equal("Bearer token", request.Authorization);
    }

    [Fact]
    public async Task GetSemanticModels_NeedsOnlyIdAndName()
    {
        _handler.SemanticModelList = () => CreateResponse(
            """
            [
                { "model": { "dbName": "1", "displayName": "Sales" } },
                {
                    "workspaceName": "Finance",
                    "galleryItem": null,
                    "model": {
                        "dbName": "2",
                        "displayName": "Budget",
                        "onPremModelConnectionString": "",
                        "creatorUser": { "givenName": "Ada" }
                    }
                }
            ]
            """);

        var models = await GetSemanticModelsAsync();

        Assert.Equal([null, "Finance"], models.Value.Select(model => model.WorkspaceName));
        Assert.Equal([null, "Ada"], models.Value.Select(model => model.Owner));
        Assert.All(models.Value, model => Assert.Equal(ServiceEndorsement.None, model.Endorsement));
        Assert.All(models.Value, model => Assert.False(model.IsExternallyHosted));
    }

    [Theory]
    [InlineData("""{ "model": { "dbName": "2" } }""", "'displayName'")]
    [InlineData("""{ "model": { "dbName": null, "displayName": "Budget" } }""", "'DbName'")]
    [InlineData("""{ "workspaceName": "Finance" }""", "'model'")]
    [InlineData("""{ "workspaceName": 5, "model": { "dbName": "3", "displayName": "Stock" } }""", "$[1].workspaceName")]
    public async Task GetSemanticModels_ReportsInvalidField(string element, string field)
    {
        _handler.SemanticModelList = () => CreateResponse(
            $$"""[{ "model": { "dbName": "1", "displayName": "Sales" } }, {{element}}]""");

        var models = await GetSemanticModelsAsync();

        Assert.Equal("power-bi/service/unexpected-response", models.Error?.Code);
        Assert.Contains(field, models.Error?.Detail);
        Assert.EndsWith("\nRequest: GET /metadata/v202303/gallery/sharedDatasets", models.Error?.Detail);
    }

    [Fact]
    public async Task GetSemanticModels_ReadsThousandsOfModels()
    {
        var ids = Enumerable.Range(0, 5_000);
        _handler.SemanticModels = [.. ids.Select(id => new SampleSemanticModel($"{id}", "Sales"))];

        var models = await GetSemanticModelsAsync();

        Assert.Equal(5_000, models.Value.Length);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task GetSemanticModels_ReturnsReasonOfFailure(Func<HttpResponseMessage> response, string code)
    {
        _handler.SemanticModelList = response;

        var models = await GetSemanticModelsAsync();

        Assert.Equal($"power-bi/service/{code}", models.Error?.Code);
    }

    [Theory]
    [InlineData("""{ "code": "PowerBINotAuthorizedException" }""", "PowerBINotAuthorizedException")]
    [InlineData("""{ "error": { "code": "TokenExpired", "message": "ada@contoso.com" } }""", "TokenExpired")]
    [InlineData("<html>Forbidden</html>", "none")]
    [InlineData("", "none")]
    public async Task GetSemanticModels_ReportsRequestAndErrorCode(string body, string errorCode)
    {
        _handler.SemanticModelList = () => new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = new StringContent(body),
        };

        var models = await GetSemanticModelsAsync();

        Assert.Equal(
            $"Status: 403 Forbidden\nError code: {errorCode}\n"
                + "Request: GET /metadata/v202303/gallery/sharedDatasets",
            models.Error?.Detail);
    }

    [Fact]
    public async Task GetSemanticModelDetails_ReturnsDetails()
    {
        var details = await GetSemanticModelDetailsAsync(_handler.SemanticModels[0].Id);

        var expected = new ServiceSemanticModelDetails(
            "11111111-0000-0000-0000-000000000000",
            "Sales",
            "Finance",
            ServiceMetadataAccess.Granted,
            IsReadOnly: false,
            new Uri("https://globalcloud.example"));
        Assert.Equal(expected, details.Value);
        Assert.Equal("Bearer token", Assert.Single(_handler.Requests).Authorization);
    }

    [Fact]
    public async Task GetSemanticModelDetails_EscapesId()
    {
        _handler.SemanticModels = [new("a b/c", "Sales")];

        var details = await GetSemanticModelDetailsAsync("a b/c");

        Assert.Equal("a b/c", details.Value.Id);
        Assert.Equal(
            "https://cluster.example/metadata/v202601/models/a%20b%2Fc/workspaceandmodel",
            Assert.Single(_handler.Requests).Address.AbsoluteUri);
    }

    [Theory]
    [InlineData("Premium", "AppFolder", 2, 15, "Granted")]
    [InlineData("Embedded", "AppFolder", 1, 11, "Granted")]
    [InlineData("PremiumPerUser", "AppFolder", 2, 2, "Granted")]
    [InlineData("DataCapacityTrial", "AppFolder", 2, 15, "Granted")]
    // Microsoft may add a new kind of capacity.
    [InlineData("SomethingNew", "AppFolder", 2, 15, "Granted")]
    [InlineData("SharedOnPremium", "AppFolder", 2, 15, "XmlaNotSupported")]
    [InlineData("DataCapacity", "MyFolder", 2, 15, "XmlaNotSupported")]
    [InlineData("DataCapacity", "AppFolder", 0, 15, "XmlaDisabled")]
    [InlineData("DataCapacity", "AppFolder", 2, 9, "WritePermissionRequired")]
    public async Task GetSemanticModelDetails_ReturnsMetadataAccess(
        string tier,
        string workspaceType,
        int xmlaSettings,
        int permissions,
        string metadataAccess)
    {
        _handler.SemanticModels =
        [
            new("1", "Sales")
            {
                CapacitySkuTier = tier,
                WorkspaceType = workspaceType,
                XmlaEndpointSettings = xmlaSettings,
                Permissions = permissions,
            },
        ];

        var details = await GetSemanticModelDetailsAsync("1");

        Assert.Equal(metadataAccess, details.Value.MetadataAccess.ToString());
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public async Task GetSemanticModelDetails_ReportsReadOnlyEndpoint(int xmlaSettings, bool isReadOnly)
    {
        _handler.SemanticModels =
        [
            new("1", "Sales")
            {
                XmlaEndpointSettings = xmlaSettings,
            },
        ];

        var details = await GetSemanticModelDetailsAsync("1");

        Assert.Equal(ServiceMetadataAccess.Granted, details.Value.MetadataAccess);
        Assert.Equal(isReadOnly, details.Value.IsReadOnly);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task GetSemanticModelDetails_ReturnsReasonOfFailure(Func<HttpResponseMessage> response, string code)
    {
        _handler.SemanticModel = response;

        var details = await GetSemanticModelDetailsAsync("1");

        Assert.Equal($"power-bi/service/{code}", details.Error?.Code);
    }

    [Fact]
    public async Task GetSemanticModelDetails_ReportsMissingField()
    {
        _handler.SemanticModel = () => CreateResponse(
            """{ "model": { "databaseName": "1", "displayName": "Sales" }, "workspace": {} }""");

        var details = await GetSemanticModelDetailsAsync("1");

        Assert.Equal("power-bi/service/unexpected-response", details.Error?.Code);
        Assert.Contains("'permissions'", details.Error?.Detail);
    }

    private static ServiceToken CreateToken(ServiceCloud cloud, string email = Email)
    {
        return new ServiceToken("token", DateTimeOffset.MaxValue, email, FakeServiceAuthenticator.TenantId, cloud);
    }

    private Task<Result<ServiceSemanticModel[]>> GetSemanticModelsAsync()
    {
        return _client.GetSemanticModelsAsync(s_clusterAddress, s_token, CancellationToken.None);
    }

    private Task<Result<ServiceSemanticModelDetails>> GetSemanticModelDetailsAsync(string id)
    {
        return _client.GetSemanticModelDetailsAsync(id, s_clusterAddress, s_token, CancellationToken.None);
    }

    /// <summary>
    /// Creates a response that .NET can't read, such as the page of a proxy server.
    /// </summary>
    private static HttpResponseMessage CreateResponseWithUnknownCharacterSet(HttpStatusCode statusCode)
    {
        var response = new HttpResponseMessage(statusCode)
        {
            Content = new StringContent("<html>Blocked</html>"),
        };
        response.Content.Headers.ContentType = MediaTypeHeaderValue.Parse("text/html; charset=windows-1252");

        return response;
    }

    private static HttpResponseMessage CreateResponse(string content)
    {
        return new HttpResponseMessage
        {
            Content = new StringContent(content),
        };
    }
}
