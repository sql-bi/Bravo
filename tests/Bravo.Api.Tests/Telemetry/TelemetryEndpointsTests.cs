using System.Net;
using System.Threading.Tasks;
using Bravo.Core.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bravo.Api.Tests.Telemetry;

public sealed class TelemetryEndpointsTests
{
    private const string Route = "/telemetry";
    private const string ConnectionString =
        "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=http://127.0.0.1:9";

    [Fact]
    public async Task GetTelemetry_ConnectionStringConfigured_ReturnsItWithTheCommonProperties()
    {
        await using var api = await TestApi.StartAsync(configureServices: services =>
            services.Configure<TelemetryOptions>(options => options.ConnectionString = ConnectionString));

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal(
            $$"""
            {
              "connectionString": "{{ConnectionString}}",
              "userId": "user-of-the-test",
              "sessionId": "session-of-the-test",
              "version": "1.2.3-test.4",
              "properties": { "ProductName": "Bravo", "InstallScope": "PerUser" }
            }
            """,
            await response.ReadJsonAsync());
    }

    // Without a connection string, the web UI creates no telemetry sender. The member is omitted from the
    // response, never written as null.
    [Fact]
    public async Task GetTelemetry_NoConnectionString_OmitsTheConnectionString()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        var telemetry = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(telemetry.TryGetProperty("connectionString", out _), telemetry.GetRawText());
        Assert.Equal(TestApi.TelemetryProperties.SessionId, telemetry.GetProperty("sessionId").GetString());
    }

    [Fact]
    public async Task GetTelemetry_WithoutTheToken_Returns401()
    {
        await using var api = await TestApi.StartAsync();
        using var client = api.CreateAnonymousClient();

        using var response = await client.GetAsync(Route, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
