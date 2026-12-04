using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using Bravo.Platform.Windows.PowerBI.Service;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service;

public sealed class HttpServiceDiscoveryTests
{
    private const string Email = "user+tag@bravo.test";

    // Text that appears only in a response body from the service. It must never end up in an error message.
    private const string ResponseBodyMarker = "body-marker-7f3a";

    private static readonly string s_discoveryJson =
        ServiceEnvironmentMapperTests.CreateDiscoveryJson(ServiceEnvironmentMapperTests.CreateEnvironmentJson("GlobalCloud"));

    private static readonly ServiceAccessToken s_accessToken = new("test-access-token", DateTimeOffset.UnixEpoch.AddHours(1));

    [Fact]
    public async Task DiscoverEnvironmentsAsync_KnownAccount_PostsToNewestCommercialCloudApiWithoutToken()
    {
        var handler = new ServiceHandler(_ => ServiceHandler.Json(s_discoveryJson));
        var discovery = CreateDiscovery(handler);

        var environments = await discovery.DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken);

        Assert.Equal("GlobalCloud", Assert.Single(environments).Name);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(
            "https://api.powerbi.com/powerbi/globalservice/v202408/environments/discover?user=user%2Btag%40bravo.test",
            request.Address.AbsoluteUri);
        Assert.Null(request.Authorization);
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_NewestApiNotFound_FallsBackToPreviousApiVersion()
    {
        var handler = new ServiceHandler(request => IsApiVersion(request, "v202408")
            ? ServiceHandler.Status(HttpStatusCode.NotFound)
            : ServiceHandler.Json(s_discoveryJson));
        var discovery = CreateDiscovery(handler);

        var environments = await discovery.DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken);

        Assert.Single(environments);
        Assert.Equal(["v202408", "v202003"], handler.Requests.Select(request => request.Address.Segments[3].TrimEnd('/')));
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_UnknownAccount_ReturnsEmptyList()
    {
        var discovery = CreateDiscovery(new ServiceHandler(_ => ServiceHandler.Status(HttpStatusCode.NotFound)));

        var environments = await discovery.DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken);

        Assert.Empty(environments);
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_ConfiguredAddress_SendsRequestToThatAddress()
    {
        var handler = new ServiceHandler(_ => ServiceHandler.Json(s_discoveryJson));
        var discovery = CreateDiscovery(handler, configuredAddress: "https://discovery.bravo.test");

        await discovery.DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken);

        Assert.Equal("discovery.bravo.test", Assert.Single(handler.Requests).Address.Host);
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_ConfiguredAddressNotHttps_ThrowsWithoutSendingRequest()
    {
        var handler = new ServiceHandler(_ => ServiceHandler.Json(s_discoveryJson));
        var discovery = CreateDiscovery(handler, configuredAddress: "http://discovery.bravo.test");

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => discovery.DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task DiscoverEnvironmentsAsync_UnexpectedStatus_ThrowsServiceRequestFailedWithStatusAndWithoutBody(HttpStatusCode status)
    {
        var discovery = CreateDiscovery(new ServiceHandler(_ => ServiceHandler.Json($"\"{ResponseBodyMarker}\"", status)));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => discovery.DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.Contains(((int)status).ToString(CultureInfo.InvariantCulture), exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ResponseBodyMarker, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_ResponseNotJson_ThrowsServiceRequestFailedWithoutBody()
    {
        var discovery = CreateDiscovery(new ServiceHandler(_ => ServiceHandler.Json($"<html>{ResponseBodyMarker}</html>")));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => discovery.DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.DoesNotContain(ResponseBodyMarker, exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{ "environments": "body-marker-7f3a" }""")]
    public async Task DiscoverEnvironmentsAsync_ResponseDoesNotMatchContract_ThrowsServiceRequestFailedWithoutBody(string json)
    {
        var discovery = CreateDiscovery(new ServiceHandler(_ => ServiceHandler.Json(json)));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => discovery.DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.DoesNotContain(ResponseBodyMarker, exception.ToString(), StringComparison.Ordinal);
    }

    // When a request can't reach the service, the application's HttpClient throws a BravoException with the
    // error code of the cause, such as a proxy that requires credentials. The web UI must get that error.
    [Fact]
    public async Task DiscoverEnvironmentsAsync_HttpClientThrowsBravoException_RethrowsIt()
    {
        var cause = new BravoException(ErrorCode.ProxyAuthenticationRequired, "The proxy server requires credentials.");
        var discovery = CreateDiscovery(new ServiceHandler(_ => throw cause));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => discovery.DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken));

        Assert.Same(cause, exception);
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_HttpClientTimeout_ThrowsServerUnreachable()
    {
        var httpClient = new HttpClient(new NeverRespondingHandler()) { Timeout = TimeSpan.FromMilliseconds(1) };
        var discovery = new HttpServiceDiscovery(httpClient, () => null);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => discovery.DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServerUnreachable, exception.Code);
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_CallerCancels_ThrowsOperationCanceled()
    {
        var discovery = new HttpServiceDiscovery(new HttpClient(new NeverRespondingHandler()), () => null);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => discovery.DiscoverEnvironmentsAsync(Email, cancellation.Token));
    }

    [Fact]
    public async Task GetClusterAddressAsync_SignedInAccount_SendsTokenToEnvironmentServiceAndReturnsClusterAddress()
    {
        var handler = new ServiceHandler(_ => ServiceHandler.Json("""{ "FixedClusterUri": "https://cluster.bravo.test/" }"""));
        var discovery = CreateDiscovery(handler);

        var cluster = await discovery.GetClusterAddressAsync(FakeServiceCredential.Environment, s_accessToken, TestContext.Current.CancellationToken);

        Assert.Equal(new Uri("https://cluster.bravo.test/"), cluster);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal("https://api.bravo.test/spglobalservice/GetOrInsertClusterUrisByTenantlocation", request.Address.AbsoluteUri);
        Assert.Equal("Bearer test-access-token", request.Authorization);
        Assert.Equal("application/json", request.ContentType);
        Assert.Equal(string.Empty, request.Body);
    }

    // An account without a Power BI license gets a 401 or a 403. Asking it to sign in again would never end.
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task GetClusterAddressAsync_ServiceRejectsToken_ThrowsServiceRequestFailedNotSignInRequired(HttpStatusCode status)
    {
        var discovery = CreateDiscovery(new ServiceHandler(_ => ServiceHandler.Status(status)));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => discovery.GetClusterAddressAsync(FakeServiceCredential.Environment, s_accessToken, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.DoesNotContain("test-access-token", exception.ToString(), StringComparison.Ordinal);
    }

    // Every later request sends the account's access token to the cluster address.
    [Theory]
    [InlineData("""{ "FixedClusterUri": "http://cluster.bravo.test/" }""")]
    [InlineData("""{ "FixedClusterUri": 42 }""")]
    [InlineData("{}")]
    public async Task GetClusterAddressAsync_NoHttpsClusterAddressInResponse_ThrowsServiceRequestFailed(string json)
    {
        var discovery = CreateDiscovery(new ServiceHandler(_ => ServiceHandler.Json(json)));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => discovery.GetClusterAddressAsync(FakeServiceCredential.Environment, s_accessToken, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
    }

    [Fact]
    public async Task GetClusterAddressAsync_ServiceAddressNotHttps_ThrowsWithoutSendingToken()
    {
        var handler = new ServiceHandler(_ => ServiceHandler.Json("""{ "FixedClusterUri": "https://cluster.bravo.test/" }"""));
        var discovery = CreateDiscovery(handler);
        var environment = FakeServiceCredential.Environment with { ServiceAddress = new Uri("http://api.bravo.test") };

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => discovery.GetClusterAddressAsync(environment, s_accessToken, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.Empty(handler.Requests);
    }

    private static HttpServiceDiscovery CreateDiscovery(ServiceHandler handler, string? configuredAddress = null)
    {
        return new HttpServiceDiscovery(new HttpClient(handler), () => configuredAddress);
    }

    private static bool IsApiVersion(HttpRequestMessage request, string version)
    {
        return request.RequestUri is { } url && url.AbsolutePath.Contains($"/{version}/", StringComparison.Ordinal);
    }

    private sealed class NeverRespondingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("An infinite delay ends only when it is canceled.");
        }
    }
}
