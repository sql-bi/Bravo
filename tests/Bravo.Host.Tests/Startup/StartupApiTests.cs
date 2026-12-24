using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Startup;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Host.Tests.Startup;

public sealed class StartupApiTests
{
    private const string ProblemTypes = "https://docs.sqlbi.com/bravo/problems/";

    private static readonly Error s_error = StartupErrors.InvalidArguments(["The first mistake.", "The second one."]);

    [Fact]
    public async Task GetStartup_ReturnsNothingWithoutArguments()
    {
        var startup = await GetStartupAsync(StartupArguments.None);

        Assert.Empty(startup);
    }

    [Fact]
    public async Task GetStartup_ReturnsReport()
    {
        var startup = await GetStartupAsync(new StartupArguments("localhost:50000", "Sales", Error: null));

        var expected = JsonNode.Parse(
            """{ "report": { "id": "1000-50000", "name": "Sales", "isLoading": false } }""");
        Assert.True(JsonNode.DeepEquals(expected, startup), startup.ToJsonString());
    }

    [Theory]
    [InlineData("localhost:50001", "power-bi/desktop/report-closed")]
    [InlineData("powerbi://api.powerbi.com", "power-bi/desktop/live-connection")]
    public async Task GetStartup_ReturnsProblemOfReport(string server, string code)
    {
        var startup = await GetStartupAsync(new StartupArguments(server, "Sales", s_error));

        Assert.False(startup.ContainsKey("report"));
        Assert.Equal(ProblemTypes + code, (string?)startup["problem"]?["type"]);
        // The server is untrusted input, so the response must not contain it.
        Assert.DoesNotContain(server, startup.ToJsonString());
    }

    [Theory]
    [InlineData("localhost:50000", null)]
    [InlineData(null, "Sales")]
    [InlineData(null, null)]
    public async Task GetStartup_ReturnsProblemOfArguments(string? server, string? database)
    {
        var startup = await GetStartupAsync(new StartupArguments(server, database, s_error));

        Assert.False(startup.ContainsKey("report"));
        Assert.Equal(ProblemTypes + "startup/invalid-arguments", (string?)startup["problem"]?["type"]);
        Assert.Equal("The first mistake. The second one.", (string?)startup["problem"]?["detail"]);
    }

    [Fact]
    public async Task GetStartup_ReturnsReportAndProblemOfArguments()
    {
        var startup = await GetStartupAsync(new StartupArguments("localhost:50000", "Sales", s_error));

        Assert.Equal("1000-50000", (string?)startup["report"]?["id"]);
        Assert.Equal(ProblemTypes + "startup/invalid-arguments", (string?)startup["problem"]?["type"]);
    }

    private static async Task<JsonObject> GetStartupAsync(StartupArguments arguments)
    {
        var instanceDiscovery = new FakeDesktopInstanceDiscovery(new DesktopInstance(1000, 50000, "Sales"));
        await using var fixture = await BravoHostFixture.StartAsync(
            instanceDiscovery: instanceDiscovery,
            startupArguments: arguments);

        var startup = await fixture.Client.GetFromJsonAsync<JsonObject>(
            "/api/startup",
            TestContext.Current.CancellationToken);

        return startup!;
    }
}
