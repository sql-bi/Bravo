using System;
using System.Linq;
using System.Net;
using System.Net.Http;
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

    private readonly ServiceClient _client;
    private readonly FakeServiceHandler _handler = new();
    private readonly HttpClient _httpClient;

    public ServiceClientTests()
    {
        _httpClient = new HttpClient(_handler);
        _client = new ServiceClient(_httpClient, ApplicationPolicies.None);
    }

    /// <summary>
    /// Gets what a call can throw or answer, and the error that it becomes.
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
        { () => new(HttpStatusCode.Forbidden), "service-unavailable" },
        { () => new(HttpStatusCode.InternalServerError), "service-unavailable" },
        { () => CreateResponse("<html>Sign in to the Wi-Fi</html>"), "service-unavailable" },
        { () => CreateResponse("null"), "service-unavailable" },
        { () => CreateResponse("""{ "environments": [{ "cloudName": "GlobalCloud" }] }"""), "service-unavailable" },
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

        Assert.Equal("power-bi/service/service-unavailable", clouds.Error?.Code);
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

        Assert.Equal("power-bi/service/service-unavailable", address.Error?.Code);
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

    private static ServiceToken CreateToken(ServiceCloud cloud, string email = Email)
    {
        return new ServiceToken("token", email, cloud);
    }

    private static HttpResponseMessage CreateResponse(string content)
    {
        return new HttpResponseMessage
        {
            Content = new StringContent(content),
        };
    }
}
