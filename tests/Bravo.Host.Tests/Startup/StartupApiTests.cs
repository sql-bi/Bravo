using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Text.Json.Nodes;
using System.Threading;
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

    private static readonly Error s_argumentsError =
        StartupErrors.InvalidArguments(["The first mistake.", "The second one."]);

    [Fact]
    public async Task WaitForStartup_ReturnsNothingWithoutArguments()
    {
        var startup = await WaitForStartupAsync(CommandLineArguments.None);

        Assert.Empty(startup);
    }

    [Fact]
    public async Task WaitForStartup_ReturnsReport()
    {
        var startup = await WaitForStartupAsync(new CommandLineArguments("localhost:50000", "Sales"));

        var expected = JsonNode.Parse(
            """
            { "report": { "id": "1000-50000", "name": "Sales", "isLoading": false, "hasLiveConnection": false } }
            """);
        Assert.True(JsonNode.DeepEquals(expected, startup), startup.ToJsonString());
    }

    [Theory]
    [InlineData("pbiazure://api.powerbi.com", """{ "semanticModelId": "Sales" }""")]
    [InlineData(
        "powerbi://api.powerbi.com/v1.0/myorg/Finance",
        """{ "semanticModelName": { "organization": "myorg", "workspaceName": "Finance", "name": "Sales" } }""")]
    public async Task WaitForStartup_ReturnsSemanticModel(string server, string expected)
    {
        var startup = await WaitForStartupAsync(new CommandLineArguments(server, "Sales"));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), startup), startup.ToJsonString());
    }

    [Fact]
    public async Task WaitForStartup_ReturnsServerModelWithoutItsAddress()
    {
        var startup = await WaitForStartupAsync(new CommandLineArguments(@"SERVER\TABULAR", "Sales"));

        Assert.Equal(["id", "name"], startup["serverModel"]!.AsObject().Select(member => member.Key));
        Assert.Equal("Sales", (string?)startup["serverModel"]!["name"]);
        Assert.DoesNotContain("SERVER", startup.ToJsonString());
    }

    [Fact]
    public async Task WaitForStartup_ReturnsProblemOfWorkspaceAddress()
    {
        const string Server = "powerbi://api.powerbi.com";

        var startup = await WaitForStartupAsync(new CommandLineArguments(Server, "Sales", s_argumentsError));

        Assert.Equal(["problem"], startup.Select(member => member.Key));
        Assert.Equal(ProblemTypes + "startup/invalid-workspace-address", (string?)startup["problem"]?["type"]);
        // The server is untrusted input, so the response must not contain it.
        Assert.DoesNotContain(Server, startup.ToJsonString());
    }

    [Theory]
    [InlineData("localhost:50000", null)]
    [InlineData(null, "Sales")]
    [InlineData(null, null)]
    public async Task WaitForStartup_ReturnsProblemOfArguments(string? server, string? database)
    {
        var startup = await WaitForStartupAsync(new CommandLineArguments(server, database, s_argumentsError));

        Assert.False(startup.ContainsKey("report"));
        Assert.Equal(ProblemTypes + "startup/invalid-arguments", (string?)startup["problem"]?["type"]);
        Assert.Equal("The first mistake. The second one.", (string?)startup["problem"]?["detail"]);
    }

    [Fact]
    public async Task WaitForStartup_ReturnsReportAndProblemOfArguments()
    {
        var startup = await WaitForStartupAsync(new CommandLineArguments("localhost:50000", "Sales", s_argumentsError));

        Assert.Equal("1000-50000", (string?)startup["report"]?["id"]);
        Assert.Equal(ProblemTypes + "startup/invalid-arguments", (string?)startup["problem"]?["type"]);
    }

    [Fact]
    public async Task WaitForStartup_WaitsForNextStart()
    {
        await using var fixture = await StartAsync(CommandLineArguments.None);
        await WaitForStartupAsync(fixture);

        var startup = WaitForStartupAsync(fixture);
        await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
        var hasWaited = !startup.IsCompleted;
        fixture.Start(new CommandLineArguments("localhost:50000", "Sales"));
        fixture.Start(new CommandLineArguments("localhost:50001", "Other"));

        Assert.True(hasWaited);
        Assert.Equal("1000-50000", (string?)(await startup)["report"]?["id"]);
        Assert.True((await WaitForStartupAsync(fixture)).ContainsKey("serverModel"));
    }

    [Fact]
    public async Task WaitForStartup_KeepsStartAfterCallerLeaves()
    {
        await using var fixture = await StartAsync(CommandLineArguments.None);
        await WaitForStartupAsync(fixture);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        // This is what happens when the page reloads.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            fixture.Client.PostAsync("/api/startup/wait", content: null, cancellation.Token));
        await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);
        fixture.Start(new CommandLineArguments("localhost:50000", "Sales"));

        Assert.True((await WaitForStartupAsync(fixture)).ContainsKey("report"));
    }

    [Fact]
    public async Task WaitForStartup_DoesNotDelayShutdown()
    {
        await using var fixture = await StartAsync(CommandLineArguments.None);
        await WaitForStartupAsync(fixture);
        var pending = fixture.Client.PostAsync(
            "/api/startup/wait",
            content: null,
            TestContext.Current.CancellationToken);
        await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);

        var stopwatch = Stopwatch.StartNew();
        await fixture.StopAsync();

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(2), $"The host stopped after {stopwatch.Elapsed}.");
        Assert.Equal(HttpStatusCode.NoContent, (await pending).StatusCode);
    }

    private static async Task<JsonObject> WaitForStartupAsync(CommandLineArguments arguments)
    {
        await using var fixture = await StartAsync(arguments);

        return await WaitForStartupAsync(fixture);
    }

    private static async Task<JsonObject> WaitForStartupAsync(BravoHostFixture fixture)
    {
        using var response = await fixture.Client.PostAsync(
            "/api/startup/wait",
            content: null,
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.ReadJsonAsync();
    }

    private static Task<BravoHostFixture> StartAsync(CommandLineArguments arguments)
    {
        var instanceDiscovery = new FakeDesktopInstanceDiscovery(new DesktopInstance(100, 1000, 50000, "Sales"));

        return BravoHostFixture.StartAsync(instanceDiscovery: instanceDiscovery, arguments: arguments);
    }
}
