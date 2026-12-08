using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBIService;
using Bravo.Platform.Windows.PowerBIService;
using Microsoft.Win32;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIService;

public sealed class PowerBIGlobalServiceClientTests : IDisposable
{
    private const string Email = "user+tag@bravo.test";

    // Text that appears only in the body of a response. It must never reach an error message.
    private const string ResponseBodyMarker = "body-marker-7f3a";

    private static readonly string s_discoveryJson = CreateDiscoveryJson(CreateEnvironmentJson("GlobalCloud"));

    private readonly PowerBIAccessToken _accessToken = new("test-access-token", DateTimeOffset.MaxValue);
    private readonly TemporaryRegistryKey _registry = new();

    public void Dispose()
    {
        _registry.Dispose();
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_KnownAccount_PostsTheEscapedEmailToTheNewestApiWithoutAToken()
    {
        var service = new TestPowerBIService(_ => TestPowerBIService.Json(s_discoveryJson));

        var environments = await CreateClient(service).DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken);

        Assert.Equal("GlobalCloud", Assert.Single(environments).Name);
        var request = Assert.Single(service.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(
            "https://api.powerbi.com/powerbi/globalservice/v202408/environments/discover?user=user%2Btag%40bravo.test",
            request.Uri.AbsoluteUri);
        Assert.Null(request.Authorization);
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_NewestApiNotFound_UsesThePreviousApiVersion()
    {
        var service = new TestPowerBIService(request => request.RequestUri!.AbsolutePath.Contains("/v202408/", StringComparison.Ordinal)
            ? TestPowerBIService.Status(HttpStatusCode.NotFound)
            : TestPowerBIService.Json(s_discoveryJson));

        var environments = await CreateClient(service).DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken);

        Assert.Single(environments);
        Assert.Equal(["v202408", "v202003"], service.Requests.Select(request => request.Uri.Segments[3].TrimEnd('/')));
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_UnknownAccount_ReturnsAnEmptyList()
    {
        var service = new TestPowerBIService(_ => TestPowerBIService.Status(HttpStatusCode.NotFound));

        var environments = await CreateClient(service).DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken);

        Assert.Empty(environments);
        Assert.Equal(2, service.Requests.Count);
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_Environment_HasTheAuthorityClientIdResourceAndServiceAddress()
    {
        var environment = Assert.Single(await DiscoverAsync(s_discoveryJson));

        Assert.Equal("GlobalCloud", environment.Name);
        Assert.Equal("Power BI", environment.Description);
        Assert.Equal(new Uri("https://login.bravo.test/common/"), environment.Authority);
        Assert.Equal("11111111-2222-3333-4444-555555555555", environment.ClientId);
        Assert.Equal("https://analysis.bravo.test/powerbi/api", environment.Resource);
        Assert.Equal(new Uri("https://api.bravo.test/"), environment.ServiceAddress);
    }

    [Theory]
    [InlineData("GlobalCloud", "Power BI")]
    [InlineData("ChinaCloud", "Power BI China (operated by 21Vianet)")]
    [InlineData("USGovCloud", "Power BI for US Government")]
    [InlineData("USGovDoDL4Cloud", "Power BI for US Government (L4)")]
    [InlineData("USGovDoDL5Cloud", "Power BI for US Government (L5)")]
    [InlineData("FutureCloud", "FutureCloud")]
    public async Task DiscoverEnvironmentsAsync_CloudName_HasTheDescriptionThatUsersSee(string cloudName, string description)
    {
        var environment = Assert.Single(await DiscoverAsync(CreateDiscoveryJson(CreateEnvironmentJson(cloudName))));

        Assert.Equal(description, environment.Description);
    }

    // The clouds in which Microsoft develops the service.
    [Theory]
    [InlineData("OneBox")]
    [InlineData("DAILY")]
    [InlineData("Int3")]
    [InlineData("PpeCloud")]
    [InlineData("ppecloud")]
    [InlineData("DXT")]
    public async Task DiscoverEnvironmentsAsync_InternalCloud_IsSkipped(string cloudName)
    {
        var environments = await DiscoverAsync(
            CreateDiscoveryJson(CreateEnvironmentJson(cloudName), CreateEnvironmentJson("GlobalCloud")));

        Assert.Equal("GlobalCloud", Assert.Single(environments).Name);
    }

    [Theory]
    [InlineData("aad")]
    [InlineData("powerbi-backend")]
    [InlineData("powerbi-desktop")]
    public async Task DiscoverEnvironmentsAsync_EnvironmentWithoutTheServiceOrTheClient_IsSkipped(string name)
    {
        var incomplete = CreateEnvironmentJson("USGovCloud").Replace($"\"{name}\"", "\"another-name\"", StringComparison.Ordinal);

        var environments = await DiscoverAsync(CreateDiscoveryJson(incomplete, CreateEnvironmentJson("GlobalCloud")));

        Assert.Equal("GlobalCloud", Assert.Single(environments).Name);
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_ElementsThatAreJsonNull_AreSkipped()
    {
        var withNullElements = CreateEnvironmentJson("GlobalCloud")
            .Replace("\"services\": [", "\"services\": [ null,", StringComparison.Ordinal)
            .Replace("\"clients\": [", "\"clients\": [ null,", StringComparison.Ordinal);

        var environment = Assert.Single(await DiscoverAsync(CreateDiscoveryJson("null", withNullElements)));

        Assert.Equal("GlobalCloud", environment.Name);
    }

    // The sign-in goes to the authority, and the access token goes to the service address, so neither may be an
    // address without TLS.
    [Theory]
    [InlineData("https://login.bravo.test/common", "http://login.bravo.test/common")]
    [InlineData("https://api.bravo.test", "http://api.bravo.test")]
    [InlineData("https://api.bravo.test", "api.bravo.test")]
    public async Task DiscoverEnvironmentsAsync_AddressThatIsNotHttps_SkipsTheEnvironment(string address, string replacement)
    {
        var insecure = CreateEnvironmentJson("GlobalCloud").Replace($"\"{address}\"", $"\"{replacement}\"", StringComparison.Ordinal);

        Assert.Empty(await DiscoverAsync(CreateDiscoveryJson(insecure)));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("""{ "environments": null }""")]
    public async Task DiscoverEnvironmentsAsync_ResponseWithoutEnvironments_ThrowsServiceRequestFailed(string json)
    {
        var exception = await Assert.ThrowsAsync<BravoException>(() => DiscoverAsync(json));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_ConfiguredAddress_SendsTheRequestToIt()
    {
        var service = new TestPowerBIService(_ => TestPowerBIService.Json(s_discoveryJson));
        var client = CreateClient(service, discoveryUrl: " https://api.powerbigov.us/discovery ");

        await client.DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken);

        Assert.StartsWith(
            "https://api.powerbigov.us/discovery/powerbi/globalservice/v202408/",
            Assert.Single(service.Requests).Uri.AbsoluteUri,
            StringComparison.Ordinal);
    }

    // An organization configures the address so that its computers never contact the commercial cloud.
    [Fact]
    public async Task DiscoverEnvironmentsAsync_ConfiguredAddressThatIsNotHttps_ThrowsWithoutSendingARequest()
    {
        var service = new TestPowerBIService(_ => TestPowerBIService.Json(s_discoveryJson));
        var client = CreateClient(service, discoveryUrl: "http://api.powerbigov.us");

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => client.DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.Empty(service.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task DiscoverEnvironmentsAsync_UnexpectedStatus_ThrowsServiceRequestFailedWithTheStatusAndWithoutTheBody(
        HttpStatusCode status)
    {
        var service = new TestPowerBIService(_ => TestPowerBIService.Json($"\"{ResponseBodyMarker}\"", status));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => CreateClient(service).DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.Contains(((int)status).ToString(CultureInfo.InvariantCulture), exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ResponseBodyMarker, exception.ToString(), StringComparison.Ordinal);
    }

    // The serializer's messages can quote the text that it couldn't read.
    [Theory]
    [InlineData($"<html>{ResponseBodyMarker}</html>", "$")]
    [InlineData("[]", "$")]
    [InlineData($$"""{ "environments": "{{ResponseBodyMarker}}" }""", "$.environments")]
    public async Task DiscoverEnvironmentsAsync_ResponseThatIsNotTheExpectedJson_ThrowsServiceRequestFailedWithThePathOnly(
        string json,
        string path)
    {
        var exception = await Assert.ThrowsAsync<BravoException>(() => DiscoverAsync(json));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.EndsWith($"at {path}.", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ResponseBodyMarker, exception.ToString(), StringComparison.Ordinal);
    }

    // When a request doesn't reach the service, the message handler of the application throws a BravoException
    // with the error code of the cause, such as a proxy that requires credentials. The web UI must get that error.
    [Fact]
    public async Task DiscoverEnvironmentsAsync_HttpClientThrowsABravoException_ThrowsIt()
    {
        var cause = new BravoException(ErrorCode.ProxyAuthenticationRequired, "The proxy server requires authentication.");
        var service = new TestPowerBIService(_ => throw cause);

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => CreateClient(service).DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken));

        Assert.Same(cause, exception);
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_HttpClientTimeout_ThrowsServerUnreachable()
    {
        var httpClient = new HttpClient(new NeverRespondingHandler()) { Timeout = TimeSpan.FromMilliseconds(1) };

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => new PowerBIGlobalServiceClient(httpClient, () => null).DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServerUnreachable, exception.Code);
    }

    [Fact]
    public async Task DiscoverEnvironmentsAsync_CallerCancels_ThrowsOperationCanceledException()
    {
        var client = CreateClient(new NeverRespondingHandler());
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.DiscoverEnvironmentsAsync(Email, cancellation.Token));
    }

    [Fact]
    public async Task GetClusterAddressAsync_AccessToken_IsSentToTheServiceAddressInAPutWithAnEmptyJsonBody()
    {
        var service = new TestPowerBIService(_ => TestPowerBIService.Json("""{ "FixedClusterUri": "https://cluster.bravo.test" }"""));

        var clusterAddress = await CreateClient(service)
            .GetClusterAddressAsync(TestPowerBIService.Environment, _accessToken, TestContext.Current.CancellationToken);

        Assert.Equal(new Uri("https://cluster.bravo.test/"), clusterAddress);
        var request = Assert.Single(service.Requests);
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal("https://api.bravo.test/spglobalservice/GetOrInsertClusterUrisByTenantlocation", request.Uri.AbsoluteUri);
        Assert.Equal("Bearer test-access-token", request.Authorization);
        Assert.Equal("application/json", request.ContentType);
        Assert.Equal(string.Empty, request.Body);
    }

    // An account without a Power BI license gets 401 or 403, and asking it to sign in again would never end.
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task GetClusterAddressAsync_ServiceRejectsTheToken_ThrowsServiceRequestFailed(HttpStatusCode status)
    {
        var service = new TestPowerBIService(_ => TestPowerBIService.Status(status));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => CreateClient(service).GetClusterAddressAsync(TestPowerBIService.Environment, _accessToken, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.DoesNotContain("test-access-token", exception.ToString(), StringComparison.Ordinal);
    }

    // Every later request sends the account's access token to the cluster address.
    [Theory]
    [InlineData("""{ "FixedClusterUri": "http://cluster.bravo.test/" }""")]
    [InlineData("""{ "FixedClusterUri": 42 }""")]
    [InlineData("{}")]
    public async Task GetClusterAddressAsync_NoHttpsClusterAddress_ThrowsServiceRequestFailed(string json)
    {
        var service = new TestPowerBIService(_ => TestPowerBIService.Json(json));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => CreateClient(service).GetClusterAddressAsync(TestPowerBIService.Environment, _accessToken, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
    }

    [Fact]
    public async Task GetClusterAddressAsync_ServiceAddressThatIsNotHttps_ThrowsWithoutSendingTheToken()
    {
        var service = new TestPowerBIService(_ => TestPowerBIService.Json("""{ "FixedClusterUri": "https://cluster.bravo.test/" }"""));
        var environment = TestPowerBIService.Environment with { ServiceAddress = new Uri("http://api.bravo.test/") };

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => CreateClient(service).GetClusterAddressAsync(environment, _accessToken, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
        Assert.Empty(service.Requests);
    }

    // The media type comes from the bytes, whatever the response header says.
    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00 }, "image/png")]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0x00 }, "image/gif")]
    [InlineData(new byte[] { 0x42, 0x4D, 0x00 }, "image/bmp")]
    public async Task GetAccountPictureAsync_Picture_ReturnsADataUrlWithTheMediaTypeOfItsBytes(byte[] picture, string mediaType)
    {
        var service = new TestPowerBIService(_ => CreatePictureResponse(picture, "text/html"));

        var dataUrl = await CreateClient(service).GetAccountPictureAsync(TestPowerBIService.CreateProfile(), TestContext.Current.CancellationToken);

        Assert.Equal($"data:{mediaType};base64,{Convert.ToBase64String(picture)}", dataUrl);
    }

    [Fact]
    public async Task GetAccountPictureAsync_SignedInAccount_RequestsItsPictureFromTheServiceAddressWithItsToken()
    {
        var service = new TestPowerBIService(_ => CreatePictureResponse([0xFF, 0xD8, 0xFF], "image/jpeg"));

        await CreateClient(service).GetAccountPictureAsync(TestPowerBIService.CreateProfile(), TestContext.Current.CancellationToken);

        var request = Assert.Single(service.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://api.bravo.test/powerbi/version/201606/resource/userPhoto/?userId=user%2Btag%40bravo.test",
            request.Uri.AbsoluteUri);
        Assert.Equal("Bearer test-access-token", request.Authorization);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, 3, true)]
    [InlineData(HttpStatusCode.OK, 3, false)]
    [InlineData(HttpStatusCode.OK, (1024 * 1024) + 1, true)]
    public async Task GetAccountPictureAsync_NoPictureNotAnImageOrTooLarge_ReturnsNull(HttpStatusCode status, int length, bool isJpeg)
    {
        var picture = new byte[length];
        if (isJpeg)
        {
            picture[0] = 0xFF;
            picture[1] = 0xD8;
            picture[2] = 0xFF;
        }

        var service = new TestPowerBIService(_ =>
        {
            var response = CreatePictureResponse(picture, "image/jpeg");
            response.StatusCode = status;
            return response;
        });

        var dataUrl = await CreateClient(service).GetAccountPictureAsync(TestPowerBIService.CreateProfile(), TestContext.Current.CancellationToken);

        Assert.Null(dataUrl);
    }

    [Fact]
    public async Task GetAccountPictureAsync_AccountMustSignInAgain_ThrowsSignInRequiredWithoutARequest()
    {
        var service = new TestPowerBIService(_ => throw new InvalidOperationException("No request is expected."));
        var credential = Substitute.For<IPowerBICredential>();
        credential.Account.Returns(new SignedInAccount { Id = "account-id", UserPrincipalName = Email });
        credential.GetAccessTokenAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new BravoException(ErrorCode.SignInRequired, "The account must sign in again."));

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => CreateClient(service).GetAccountPictureAsync(TestPowerBIService.CreateProfile(credential), TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.SignInRequired, exception.Code);
        Assert.Empty(service.Requests);
    }

    [Fact]
    public void ReadDiscoveryUrl_NoValue_ReturnsNull()
    {
        Assert.Null(ReadDiscoveryUrl());
    }

    [Theory]
    [InlineData(@"SOFTWARE\Policies\Microsoft\Microsoft Power BI")]
    [InlineData(@"SOFTWARE\WOW6432Node\Policies\Microsoft\Microsoft Power BI")]
    [InlineData(@"SOFTWARE\Microsoft\Microsoft Power BI")]
    [InlineData(@"SOFTWARE\WOW6432Node\Microsoft\Microsoft Power BI")]
    public void ReadDiscoveryUrl_ValueInOneKey_ReturnsIt(string keyName)
    {
        SetDiscoveryUrl(keyName, "https://api.powerbigov.us");

        Assert.Equal("https://api.powerbigov.us", ReadDiscoveryUrl());
    }

    // A value that a policy deployed, in either registry view, comes before the value of a setup program.
    [Fact]
    public void ReadDiscoveryUrl_ValuesInAPolicyKeyAndInAnotherKey_ReturnsThePolicyValue()
    {
        SetDiscoveryUrl(@"SOFTWARE\Microsoft\Microsoft Power BI", "https://api.powerbigov.us");
        SetDiscoveryUrl(@"SOFTWARE\WOW6432Node\Policies\Microsoft\Microsoft Power BI", "https://api.high.powerbigov.us");

        Assert.Equal("https://api.high.powerbigov.us", ReadDiscoveryUrl());
    }

    [Fact]
    public void ReadDiscoveryUrl_EmptyValueOrValueThatIsNotAString_IsIgnored()
    {
        SetDiscoveryUrl(@"SOFTWARE\Policies\Microsoft\Microsoft Power BI", string.Empty);
        _registry.SetValue(@"root\SOFTWARE\Microsoft\Microsoft Power BI", "PowerBIDiscoveryUrl", 1, RegistryValueKind.DWord);

        Assert.Null(ReadDiscoveryUrl());
    }

    // A value that can't be read isn't the same as no value, because the discovery would then go to the commercial
    // cloud.
    [Fact]
    public void ReadDiscoveryUrl_KeyThatCannotBeRead_ThrowsServiceRequestFailed()
    {
        _registry.DenyRead(@"root\SOFTWARE\Policies\Microsoft\Microsoft Power BI");

        var exception = Assert.Throws<BravoException>(ReadDiscoveryUrl);

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
    }

    private static string CreateDiscoveryJson(params string[] environments)
    {
        return $$"""{ "environments": [ {{string.Join(", ", environments)}} ] }""";
    }

    private static string CreateEnvironmentJson(string cloudName)
    {
        return $$"""
            {
              "cloudName": "{{cloudName}}",
              "services": [
                { "name": "aad", "endpoint": "https://login.bravo.test/common", "resourceId": "https://graph.bravo.test" },
                { "name": "powerbi-backend", "endpoint": "https://api.bravo.test", "resourceId": "https://analysis.bravo.test/powerbi/api" }
              ],
              "clients": [
                { "name": "powerbi-msolap", "appId": "99999999-2222-3333-4444-555555555555", "redirectUri": "urn:ietf:wg:oauth:2.0:oob" },
                { "name": "powerbi-desktop", "appId": "11111111-2222-3333-4444-555555555555", "redirectUri": "https://login.bravo.test/common/oauth2/nativeclient" }
              ]
            }
            """;
    }

    private static PowerBIGlobalServiceClient CreateClient(HttpMessageHandler service, string? discoveryUrl = null)
    {
        return new PowerBIGlobalServiceClient(new HttpClient(service), () => discoveryUrl);
    }

    private static Task<IReadOnlyList<PowerBIEnvironment>> DiscoverAsync(string json)
    {
        var service = new TestPowerBIService(_ => TestPowerBIService.Json(json));

        return CreateClient(service).DiscoverEnvironmentsAsync(Email, TestContext.Current.CancellationToken);
    }

    private static HttpResponseMessage CreatePictureResponse(byte[] picture, string mediaType)
    {
        var content = new ByteArrayContent(picture);
        content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private void SetDiscoveryUrl(string keyName, string url)
    {
        _registry.SetValue($@"root\{keyName}", "PowerBIDiscoveryUrl", url, RegistryValueKind.String);
    }

    // The test's own key stands in for HKEY_LOCAL_MACHINE. No test reads or writes the Power BI keys of the computer.
    private string? ReadDiscoveryUrl()
    {
        using var root = Registry.CurrentUser.CreateSubKey(_registry.GetSubKeyName("root"));

        return PowerBIGlobalServiceClient.ReadDiscoveryUrl(root);
    }

    private sealed class NeverRespondingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("An infinite delay ends only when it's canceled.");
        }
    }
}
