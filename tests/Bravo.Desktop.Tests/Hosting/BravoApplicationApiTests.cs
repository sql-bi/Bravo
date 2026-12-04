using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Api.Security;
using Bravo.Api.Server;
using Bravo.Desktop.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bravo.Desktop.Tests.Hosting;

/// <summary>
/// Starts the host the same way the application builds it, with the API on a real socket and without a window.
/// </summary>
public sealed class BravoApplicationApiTests : IAsyncLifetime
{
    private readonly TemporaryDirectory _appData = new();
    private readonly BravoApplication _app;
    private readonly HttpClient _client = CreateClient();

    public BravoApplicationApiTests()
    {
        _app = TestHost.CreateBuilder(_appData).Build();
    }

    public async ValueTask InitializeAsync()
    {
        await _app.StartAsync(TestContext.Current.CancellationToken);

        var token = _app.Services.GetRequiredService<ApiToken>().Value;
        _client.BaseAddress = _app.Services.GetRequiredService<IApiAddressProvider>().GetAddress();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
        _appData.Dispose();
    }

    [Fact]
    public async Task Start_Host_ServesTheApiOnTheLoopbackAddress()
    {
        using var response = await _client.GetAsync("/application", TestContext.Current.CancellationToken);

        Assert.Equal(IPAddress.Loopback.ToString(), _client.BaseAddress!.Host);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Start_Host_Returns401ForARequestWithoutTheToken()
    {
        using var anonymous = CreateClient();
        anonymous.BaseAddress = _client.BaseAddress;

        using var response = await anonymous.GetAsync("/application", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // The origin must not change between versions. The web UI keeps its data in localStorage, which belongs to
    // the origin.
    [Fact]
    public async Task Preflight_FromTheMainWindowOrigin_IsAllowed()
    {
        const string MainWindowOrigin = "https://bravo.invalid";
        using var request = new HttpRequestMessage(HttpMethod.Options, "/application");
        request.Headers.Add("Origin", MainWindowOrigin);
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "authorization");

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(MainWindowOrigin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task Start_Host_ReportsTheVersionAndTheKindOfItsBuild()
    {
        using var response = await _client.GetAsync("/application", TestContext.Current.CancellationToken);

        var application = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal(TestHost.Version, application.GetProperty("version").GetString());
        Assert.True(application.GetProperty("isDevelopmentBuild").GetBoolean());
    }

    // If the host left the request pending, shutdown would be delayed for the entire shutdown timeout and the
    // request would then be aborted, so the web UI would get an error instead of a response.
    [Fact]
    public async Task Stop_WhileARequestWaitsForAnEvent_CompletesItWithNoEvent()
    {
        var listener = _app.Services.GetRequiredService<DiagnosticListener>();
        using var requestStarted = new RequestStartedSignal(listener, "/events");
        var waiting = _client.GetAsync("/events", TestContext.Current.CancellationToken);
        await requestStarted.Started.WaitAsync(TestContext.Current.CancellationToken);

        await _app.StopAsync(TestContext.Current.CancellationToken);

        using var response = await waiting;
        var batch = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, batch.GetProperty("events").GetArrayLength());
    }

    // Bypass the proxy so that requests go straight to the host socket, regardless of the machine's proxy
    // settings.
    private static HttpClient CreateClient()
    {
        return new HttpClient(new SocketsHttpHandler { UseProxy = false }, disposeHandler: true);
    }
}
