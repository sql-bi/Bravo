using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Host.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Host.Tests.PowerBI.Desktop;

public sealed class DesktopReportApiTests(BravoHostFixture fixture)
{
    private const string ReportsPath = "/api/power-bi/desktop/reports";

    private readonly BravoHostFixture _fixture = fixture;

    [Fact]
    public async Task GetReports_ReturnsEmptyListWithoutPowerBIDesktop()
    {
        var reports = await GetReportsAsync(_fixture);

        Assert.Empty(reports);
    }

    [Fact]
    public async Task GetReports_RequiresApiKey()
    {
        using var response = await _fixture.AnonymousClient.GetAsync(
            ReportsPath,
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetReports_ReturnsProblemOfReportWithFailedConnection()
    {
        // Nothing can listen on port 0, so the connection fails at once.
        var instance = new DesktopInstance(EnginePort: 0, "Sales");
        var instanceDiscovery = new FakeDesktopInstanceDiscovery(instance);
        await using var fixture = await BravoHostFixture.StartAsync(instanceDiscovery: instanceDiscovery);

        var reports = await GetReportsAsync(fixture);

        var report = Assert.Single(reports)!.AsObject();
        Assert.Equal("Sales", (string?)report["reportName"]);
        Assert.Equal("localhost:0", (string?)report["serverName"]);
        Assert.False(report.ContainsKey("databaseName"));
        var problem = report["problem"]!;
        Assert.Equal(
            "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/connection-failed",
            (string?)problem["type"]);
        Assert.Equal("Bravo can't connect to the report's model.", (string?)problem["title"]);
        Assert.Equal(typeof(DesktopReportException).ToString(), (string?)problem["exception"]!["type"]);
    }

    [Fact]
    public void DesktopReportInfo_HasDatabaseOfUsableReport()
    {
        var report = new DesktopReport("Sales", "localhost:50000", "Model");

        var info = Serialize(new DesktopReportInfo(report));

        var expected = JsonNode.Parse("""
            { "reportName": "Sales", "serverName": "localhost:50000", "databaseName": "Model" }
            """);
        Assert.True(JsonNode.DeepEquals(expected, info), info?.ToJsonString());
    }

    [Fact]
    public void DesktopReportInfo_HasProblemOfReportWithLiveConnection()
    {
        var error = DesktopReportException.LiveConnection("localhost:50000");
        var report = new DesktopReport("Sales", "localhost:50000", error);

        var info = Serialize(new DesktopReportInfo(report))!.AsObject();

        Assert.False(info.ContainsKey("databaseName"));
        Assert.Equal(
            "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/live-connection",
            (string?)info["problem"]!["type"]);
    }

    private static async Task<JsonArray> GetReportsAsync(BravoHostFixture fixture)
    {
        var reports = await fixture.Client.GetFromJsonAsync<JsonArray>(
            ReportsPath,
            TestContext.Current.CancellationToken);

        return reports!;
    }

    private JsonNode? Serialize(DesktopReportInfo info)
    {
        return JsonSerializer.SerializeToNode(info, _fixture.SerializerOptions);
    }
}
