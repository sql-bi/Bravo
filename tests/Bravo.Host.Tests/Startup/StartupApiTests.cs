using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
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
            """{ "report": { "id": "1000-50000", "name": "Sales", "isLoading": false } }""");
        Assert.True(JsonNode.DeepEquals(expected, startup), startup.ToJsonString());
    }

    [Theory]
    [InlineData("localhost:50001", "power-bi/desktop/report-closed")]
    [InlineData("powerbi://api.powerbi.com", "power-bi/desktop/live-connection")]
    public async Task WaitForStartup_ReturnsProblemOfReport(string server, string code)
    {
        var startup = await WaitForStartupAsync(new CommandLineArguments(server, "Sales", s_argumentsError));

        Assert.False(startup.ContainsKey("report"));
        Assert.Equal(ProblemTypes + code, (string?)startup["problem"]?["type"]);
        // The server is untrusted input, so the response must not contain it.
        Assert.DoesNotContain(server, startup.ToJsonString());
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
        Assert.True((await WaitForStartupAsync(fixture)).ContainsKey("problem"));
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
    public async Task WaitForStartup_KeepsStartWhenCallerLeavesDuringSearch()
    {
        // With this title, the search for the report has to ask the engine.
        var instance = new DesktopInstance(100, 1000, 50000, "Untitled - Power BI Desktop");
        var engineClient = new FakeDesktopEngineClient
        {
            FrozenInstances = [instance],
        };
        await using var fixture = await BravoHostFixture.StartAsync(
            instanceDiscovery: new FakeDesktopInstanceDiscovery(instance),
            engineClient: engineClient,
            arguments: new CommandLineArguments(instance.Server, "Sales"));
        fixture.Start(new CommandLineArguments("localhost:50001", "Other"));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            fixture.Client.PostAsync("/api/startup/wait", content: null, cancellation.Token));
        await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);
        engineClient.FrozenInstances = [];

        var startups = new[]
        {
            await WaitForStartupAsync(fixture),
            await WaitForStartupAsync(fixture),
        };
        Assert.Contains(startups, startup => (string?)startup["report"]?["id"] == "1000-50000");
        Assert.Contains(startups, startup => startup.ContainsKey("problem"));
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
        var startup = await response.Content.ReadFromJsonAsync<JsonObject>(TestContext.Current.CancellationToken);

        return startup!;
    }

    private static Task<BravoHostFixture> StartAsync(CommandLineArguments arguments)
    {
        var instanceDiscovery = new FakeDesktopInstanceDiscovery(new DesktopInstance(100, 1000, 50000, "Sales"));

        return BravoHostFixture.StartAsync(instanceDiscovery: instanceDiscovery, arguments: arguments);
    }
}
