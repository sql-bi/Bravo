using System.Net;
using System.Text.Json;
using Xunit;

namespace Bravo.Host.Tests.Hosting;

public sealed class BravoApplicationTests(HostFixture host)
{
    private const string AnyApiRoute = "/api/bootstrap";

    [Fact]
    public void WriteConnectionInfo_WritesAddressAndTokenAsOneJsonLine()
    {
        using var output = new StringWriter();

        host.App.WriteConnectionInfo(output);

        var line = Assert.Single(output.ToString().Split(output.NewLine, StringSplitOptions.RemoveEmptyEntries));
        var connection = JsonSerializer.Deserialize<JsonElement>(line);
        Assert.Equal(host.Token, connection.GetProperty("token").GetString());

        var address = new Uri(connection.GetProperty("address").GetString()!);
        Assert.Equal("http", address.Scheme);
        Assert.Equal(IPAddress.Loopback.ToString(), address.Host);
        Assert.NotEqual(0, address.Port);
    }

    [Fact]
    public async Task Run_InDevelopment_LogsTheAddressWithTheToken()
    {
        await using var process = await HostProcess.StartAsync("--environment", "Development");

        Assert.True(await process.WaitForStandardErrorAsync(process.Token));
    }

    [Fact]
    public async Task Run_InDevelopmentWithStopOnStdinClose_DoesNotLogTheToken()
    {
        await using var process = await HostProcess.StartAsync(
            "--environment", "Development", "--stop-on-stdin-close", "true");

        process.CloseStandardInput();
        await process.WaitForExitAsync();

        Assert.DoesNotContain(process.Token, process.StandardError);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    public async Task Request_ForLoopbackHostName_IsAccepted(string hostName)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, AnyApiRoute);
        request.Headers.Host = $"{hostName}:{host.Client.BaseAddress!.Port}";

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Request_ForAnotherHostName_IsRejected()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, AnyApiRoute);
        request.Headers.Host = "rebound.example";

        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Preflight_FromAnotherOrigin_GetsNoCorsHeaders()
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, AnyApiRoute);
        request.Headers.Add("Origin", "https://other.example");
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "authorization");

        using var response = await host.AnonymousClient.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.False(response.IsSuccessStatusCode);
        Assert.DoesNotContain(
            response.Headers,
            header => header.Key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Root_ReturnsThePage_WithoutToken()
    {
        using var response = await host.AnonymousClient.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);

        var page = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("<div class=\"root\">", page);
    }

    [Fact]
    public async Task StaticFile_IsServed_WithoutToken()
    {
        var requestUri = "/favicons/icon-228.png";

        using var response = await host.AnonymousClient.GetAsync(requestUri, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
    }
}
