using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Host.Tests.Hosting;

public sealed class LoopbackServerExtensionsTests(BravoApplicationFixture fixture)
{
    [Fact]
    public void Address_IsOnLoopback_WithAnAssignedPort()
    {
        var address = fixture.App.Address;

        Assert.Equal(Uri.UriSchemeHttp, address.Scheme);
        Assert.Equal(IPAddress.Loopback.ToString(), address.Host);
        Assert.NotEqual(0, address.Port);
    }

    [Fact]
    public async Task Request_ForLocalhost_IsAccepted()
    {
        using var response = await SendWithHostAsync($"localhost:{fixture.App.Address.Port}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Request_ForAnotherHost_IsRejected()
    {
        using var response = await SendWithHostAsync("rebound.example");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendWithHostAsync(string host)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, BravoApplicationFixture.AnyApiRoute);
        request.Headers.Host = host;

        return await fixture.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
