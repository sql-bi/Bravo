using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Api.Security;
using Bravo.Api.Server;
using Bravo.Core.Errors;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Hosting;
using Bravo.Desktop.Logging;
using Bravo.Desktop.Tests.Logging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bravo.Desktop.Tests.Hosting;

/// <summary>
/// Starts the host the same way the application builds it, with the API on a real socket and without a window.
/// </summary>
public sealed class BravoApplicationApiTests : IAsyncLifetime
{
    private const string FailingRoute = "/test/failure";
    private const string ExceptionHandlerCategory = "Bravo.Api.Problems.BravoExceptionHandler";

    private readonly TemporaryDirectory _appData = new();
    private readonly BravoApplication _app;
    private readonly HttpClient _client = CreateClient();

    public BravoApplicationApiTests()
    {
        var builder = TestHost.CreateBuilder(_appData);
        builder.Services.AddSingleton<IStartupFilter, FailingRouteStartupFilter>();
        _app = builder.Build();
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

    // A development build has no connection string unless it's started with a telemetry endpoint, so the web
    // UI sends no telemetry either.
    [Fact]
    public async Task GetTelemetry_DevelopmentBuildWithoutATelemetryEndpoint_ReturnsTheSessionIdAndNoConnectionString()
    {
        using var response = await _client.GetAsync("/telemetry", TestContext.Current.CancellationToken);

        var telemetry = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        var session = _app.Services.GetRequiredService<TelemetrySession>();
        Assert.False(telemetry.TryGetProperty("connectionString", out _), telemetry.GetRawText());
        Assert.Equal(session.Id, telemetry.GetProperty("sessionId").GetString());
        Assert.Equal(TestHost.Version, telemetry.GetProperty("version").GetString());
        Assert.Equal("None", telemetry.GetProperty("properties").GetProperty("PublishMode").GetString());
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

    // The web UI's diagnostics pane reads the host log through the API.
    [Fact]
    public async Task GetLog_AfterARequestFailed_HasItsRecordWithTheTraceIdOfTheProblemDetails()
    {
        using var response = await _client.GetAsync(FailingRoute, TestContext.Current.CancellationToken);

        var traceId = await ReadTraceIdAsync(response);
        var log = await _client.GetFromJsonAsync<JsonElement>("/log", TestContext.Current.CancellationToken);
        var record = Assert.Single(
            log.GetProperty("records").EnumerateArray(),
            record => record.GetProperty("category").GetString() == ExceptionHandlerCategory);
        Assert.Equal("Warning", record.GetProperty("level").GetString());
        Assert.Equal(traceId, record.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task Request_ThatFails_IsWrittenToTheLogFileWithTheTraceIdOfTheProblemDetails()
    {
        using var response = await _client.GetAsync(FailingRoute, TestContext.Current.CancellationToken);

        var traceId = await ReadTraceIdAsync(response);
        Assert.Contains(
            $" Warning {traceId} {ExceptionHandlerCategory}[1] ",
            ReadLogFile(),
            StringComparison.Ordinal);
    }

    // Requests are handled after the host has started, so no request shares a trace ID with the startup records
    // or with another request.
    [Fact]
    public async Task Requests_TwoRequests_HaveDifferentTraceIds()
    {
        using var first = await _client.GetAsync(FailingRoute, TestContext.Current.CancellationToken);
        using var second = await _client.GetAsync(FailingRoute, TestContext.Current.CancellationToken);

        Assert.NotEqual(await ReadTraceIdAsync(first), await ReadTraceIdAsync(second));
    }

    [Fact]
    public async Task Log_SecretsInRequests_AreNeverLogged()
    {
        const string Secret = "planted-secret-6f1c0b";
        using var anonymous = CreateClient();
        anonymous.BaseAddress = _client.BaseAddress;
        anonymous.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Secret);

        var options = await _client.GetFromJsonAsync<JsonNode>("/options", TestContext.Current.CancellationToken);
        options!["proxy"]!["type"] = "Custom";
        options["proxy"]!["address"] = $"http://user:{Secret}@proxy.test";

        using var unauthorized = await anonymous.GetAsync("/application", TestContext.Current.CancellationToken);
        using var failed = await _client.GetAsync($"{FailingRoute}?password={Secret}", TestContext.Current.CancellationToken);
        using var saved = await _client.PutAsJsonAsync("/options", options, TestContext.Current.CancellationToken);

        var token = _app.Services.GetRequiredService<ApiToken>().Value;
        var logged = ReadLogFile() + await _client.GetStringAsync("/log", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Contains(nameof(ErrorCode.UpdateCheckFailed), logged, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, logged, StringComparison.Ordinal);
        Assert.DoesNotContain(token, logged, StringComparison.Ordinal);
    }

    // A problem details traceId has the form 00-{trace ID}-{span ID}-{flags}.
    private static async Task<string> ReadTraceIdAsync(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

        return problem.GetProperty("traceId").GetString()!.Split('-')[1];
    }

    private string ReadLogFile()
    {
        return LogFile.ReadAllText(_app.Services.GetRequiredService<FileLoggerProvider>().LogFilePath!);
    }

    // Bypass the proxy so that requests go straight to the host socket, regardless of the machine's proxy
    // settings.
    private static HttpClient CreateClient()
    {
        return new HttpClient(new SocketsHttpHandler { UseProxy = false }, disposeHandler: true);
    }

    // Adds a route that fails with a BravoException, as a route does when a use case reports an error. The
    // branch runs after the application's own pipeline, so it handles only a request that matches no route.
    private sealed class FailingRouteStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                next(app);
                app.MapWhen(context => context.Request.Path == FailingRoute, failing => failing.Run(Fail));
            };
        }

        private static Task Fail(HttpContext context)
        {
            throw new BravoException(ErrorCode.UpdateCheckFailed, "The update feed can't be read.");
        }
    }
}
