using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Desktop;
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
    public async Task GetReports_ReturnsOpenReports()
    {
        var instanceDiscovery = new FakeDesktopInstanceDiscovery(new DesktopInstance(100, 1000, 50000, "Sales"));
        await using var fixture = await BravoHostFixture.StartAsync(instanceDiscovery: instanceDiscovery);

        var reports = await GetReportsAsync(fixture);

        var expected = JsonNode.Parse(
            """[{ "id": "1000-50000", "name": "Sales", "isLoading": false, "hasLiveConnection": false }]""");
        Assert.True(JsonNode.DeepEquals(expected, reports), reports.ToJsonString());
    }

    private static async Task<JsonArray> GetReportsAsync(BravoHostFixture fixture)
    {
        var reports = await fixture.Client.GetFromJsonAsync<JsonArray>(
            ReportsPath,
            TestContext.Current.CancellationToken);

        return reports!;
    }
}
