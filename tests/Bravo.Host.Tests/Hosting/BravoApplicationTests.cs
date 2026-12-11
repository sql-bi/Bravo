using System;
using System.Net.Http;
using System.Threading.Tasks;
using Bravo.Host.Hosting;
using Microsoft.Net.Http.Headers;
using Xunit;

namespace Bravo.Host.Tests.Hosting;

public sealed class BravoApplicationTests(BravoApplicationFixture fixture)
{
    [Fact]
    public void Address_BeforeStart_Throws()
    {
        using var app = BravoApplication.CreateBuilder([]).Build();

        Assert.Throws<InvalidOperationException>(() => app.Address);
    }

    [Fact]
    public async Task ApiToken_IsNewForEachApplication()
    {
        await using var other = await BravoApplicationFixture.StartApplicationAsync();

        Assert.NotEqual(fixture.App.ApiToken, other.ApiToken);
    }

    [Fact]
    public async Task Preflight_FromAnotherOrigin_GetsNoCorsHeaders()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, BravoApplicationFixture.AnyApiRoute);
        request.Headers.Add(HeaderNames.Origin, "https://other.example");
        request.Headers.Add(HeaderNames.AccessControlRequestMethod, HttpMethod.Get.Method);
        request.Headers.Add(HeaderNames.AccessControlRequestHeaders, HeaderNames.Authorization);

        using var response = await fixture.AnonymousClient.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.False(response.IsSuccessStatusCode);
        Assert.DoesNotContain(
            response.Headers,
            header => header.Key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
    }
}
