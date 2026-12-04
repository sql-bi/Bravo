using System;
using System.Collections.Generic;
using System.Text.Json;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using Bravo.Platform.Windows.PowerBI.Service;
using Bravo.Platform.Windows.PowerBI.Service.Contracts;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service;

public sealed class ServiceEnvironmentMapperTests
{
    [Fact]
    public void Map_ServiceEnvironment_ReturnsAuthorityClientIdResourceAndServiceAddress()
    {
        var environments = Map(CreateDiscoveryJson(CreateEnvironmentJson("GlobalCloud")));

        var environment = Assert.Single(environments);
        Assert.Equal("GlobalCloud", environment.Name);
        Assert.Equal("Power BI", environment.Description);
        Assert.Equal(new Uri("https://login.bravo.test/common"), environment.Authority);
        Assert.Equal("11111111-2222-3333-4444-555555555555", environment.ClientId);
        Assert.Equal("https://analysis.bravo.test/powerbi/api", environment.Resource);
        Assert.Equal(new Uri("https://api.bravo.test"), environment.ServiceAddress);
    }

    [Theory]
    [InlineData("GlobalCloud", "Power BI")]
    [InlineData("ChinaCloud", "Power BI China (operated by 21Vianet)")]
    [InlineData("USGovCloud", "Power BI for US Government")]
    [InlineData("USGovDoDL4Cloud", "Power BI for US Government (L4)")]
    [InlineData("USGovDoDL5Cloud", "Power BI for US Government (L5)")]
    [InlineData("FutureCloud", "FutureCloud")]
    public void Map_CloudName_MapsToDescriptionShownToUser(string cloudName, string description)
    {
        var environment = Assert.Single(Map(CreateDiscoveryJson(CreateEnvironmentJson(cloudName))));

        Assert.Equal(description, environment.Description);
    }

    // Clouds where Microsoft develops the service. Microsoft's own accounts get them too.
    [Theory]
    [InlineData("OneBox")]
    [InlineData("DAILY")]
    [InlineData("Int3")]
    [InlineData("PpeCloud")]
    [InlineData("ppecloud")]
    [InlineData("DXT")]
    public void Map_MicrosoftInternalCloud_SkipsIt(string cloudName)
    {
        var environments = Map(CreateDiscoveryJson(CreateEnvironmentJson(cloudName), CreateEnvironmentJson("GlobalCloud")));

        Assert.Equal("GlobalCloud", Assert.Single(environments).Name);
    }

    [Theory]
    [InlineData("aad")]
    [InlineData("powerbi-backend")]
    [InlineData("powerbi-desktop")]
    public void Map_EnvironmentMissingServiceOrSignInClient_SkipsIt(string missing)
    {
        var incomplete = CreateEnvironmentJson("USGovCloud").Replace($"\"{missing}\"", "\"another-name\"", StringComparison.Ordinal);

        var environments = Map(CreateDiscoveryJson(incomplete, CreateEnvironmentJson("GlobalCloud")));

        Assert.Equal("GlobalCloud", Assert.Single(environments).Name);
    }

    // The access token goes to the environment's service address and the sign-in goes to its authority, so
    // neither may be an address without TLS.
    [Theory]
    [InlineData("https://login.bravo.test/common", "http://login.bravo.test/common")]
    [InlineData("https://api.bravo.test", "http://api.bravo.test")]
    [InlineData("https://api.bravo.test", "api.bravo.test")]
    public void Map_AuthorityOrServiceAddressNotHttps_SkipsEnvironment(string address, string replacement)
    {
        var insecure = CreateEnvironmentJson("GlobalCloud").Replace($"\"{address}\"", $"\"{replacement}\"", StringComparison.Ordinal);

        Assert.Empty(Map(CreateDiscoveryJson(insecure)));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("""{ "environments": null }""")]
    public void Map_ResponseWithoutEnvironments_ThrowsServiceRequestFailed(string json)
    {
        var exception = Assert.Throws<BravoException>(() => Map(json));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
    }

    internal static string CreateDiscoveryJson(params string[] environments)
    {
        return $$"""{ "environments": [ {{string.Join(", ", environments)}} ] }""";
    }

    internal static string CreateEnvironmentJson(string cloudName)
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

    // Deserializes the response as HttpServiceDiscovery does, so the tests also cover the member names of the
    // contract types.
    private static List<ServiceEnvironment> Map(string json)
    {
        return ServiceEnvironmentMapper.Map(JsonSerializer.Deserialize<DiscoveryResponse>(json));
    }
}
