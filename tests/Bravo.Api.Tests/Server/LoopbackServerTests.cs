using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Bravo.Api.Security;
using Bravo.Api.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bravo.Api.Tests.Server;

/// <summary>
/// Tests the API on a real socket. Kestrel listens on the loopback address, on a port assigned by the
/// operating system.
/// </summary>
public sealed class LoopbackServerTests
{
    private const string Route = "/application";

    [Fact]
    public async Task GetAddress_AfterTheStart_IsTheLoopbackAddressWithAnAssignedPort()
    {
        await using var app = BuildApplication();
        await app.StartAsync(TestContext.Current.CancellationToken);

        var address = app.Services.GetRequiredService<IApiAddressProvider>().GetAddress();

        Assert.Equal(Uri.UriSchemeHttp, address.Scheme);
        Assert.Equal(IPAddress.Loopback.ToString(), address.Host);
        Assert.NotEqual(0, address.Port);
    }

    [Fact]
    public async Task GetAddress_BeforeTheStart_Throws()
    {
        await using var app = BuildApplication();

        var provider = app.Services.GetRequiredService<IApiAddressProvider>();

        Assert.Throws<InvalidOperationException>(provider.GetAddress);
    }

    [Fact]
    public async Task Request_WithTheToken_SucceedsWithoutAServerHeader()
    {
        await using var app = BuildApplication();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = CreateClient(app);

        using var response = await client.GetAsync(Route, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(response.Headers.Server);
    }

    [Fact]
    public async Task Request_WithoutAToken_Returns401()
    {
        await using var app = BuildApplication();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = CreateClient(app);
        client.DefaultRequestHeaders.Authorization = null;

        using var response = await client.GetAsync(Route, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static WebApplication BuildApplication()
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseLoopbackServer();
        builder.Services.AddTestHostServices();
        builder.Services.AddApi();

        var app = builder.Build();
        app.UseApi();
        return app;
    }

    // Bypass the proxy so that the request goes straight to the socket, regardless of the machine's proxy
    // settings.
    private static HttpClient CreateClient(WebApplication app)
    {
        var handler = new SocketsHttpHandler { UseProxy = false };
        var client = new HttpClient(handler, disposeHandler: true)
        {
            BaseAddress = app.Services.GetRequiredService<IApiAddressProvider>().GetAddress(),
        };
        var token = app.Services.GetRequiredService<ApiToken>().Value;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
