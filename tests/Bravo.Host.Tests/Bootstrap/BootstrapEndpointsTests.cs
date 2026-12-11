using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace Bravo.Host.Tests.Bootstrap;

public sealed class BootstrapEndpointsTests(HostFixture host)
{
    private const string BootstrapRoute = "/api/bootstrap";

    [Fact]
    public async Task Bootstrap_ReturnsVersionAndCulture()
    {
        var bootstrap = await host.Client.GetFromJsonAsync<JsonElement>(
            BootstrapRoute, TestContext.Current.CancellationToken);

        // The version is SemVer 2 without build metadata: 1.1.0-beta.1 on main, 1.1.0-beta.1.g1a2b3c4d5e on other
        // branches.
        Assert.Matches(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$", bootstrap.GetProperty("version").GetString());
        Assert.Equal(
            CultureInfo.CurrentCulture.IetfLanguageTag,
            bootstrap.GetProperty("culture").GetProperty("ietfLanguageTag").GetString());
        Assert.False(bootstrap.GetProperty("debug").GetBoolean());
    }

    [Fact]
    public async Task Bootstrap_InDevelopment_TurnsDebugOn()
    {
        await using var app = await HostFixture.StartHostAsync("--environment", "Development");
        using var client = HostFixture.CreateClient(app.ConnectionInfo, withToken: true);

        var bootstrap = await client.GetFromJsonAsync<JsonElement>(
            BootstrapRoute, TestContext.Current.CancellationToken);

        Assert.True(bootstrap.GetProperty("debug").GetBoolean());
    }
}
