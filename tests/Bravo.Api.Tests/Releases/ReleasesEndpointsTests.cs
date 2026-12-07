using System;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Policies;
using Bravo.Core.Tests.Updates;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bravo.Api.Tests.Releases;

public sealed class ReleasesEndpointsTests
{
    private const string Route = "/releases/latest";

    [Fact]
    public async Task GetLatestRelease_NewerRelease_ReturnsItsVersionAndTheFileOfThisCopy()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        // The test environment is a build without the .NET runtime, and no MSI package installed it.
        var expected = """
            {
              "version": "1.1.0",
              "isNewer": true,
              "downloadAddress": "https://github.com/sql-bi/Bravo/releases/download/v1.1.0/Bravo.1.1.0.x64-frameworkdependent-portable.zip",
              "releaseNotesAddress": "https://github.com/sql-bi/Bravo/releases/tag/v1.1.0"
            }
            """;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal(expected, await response.ReadJsonAsync());
    }

    // The fourth component only distinguishes the builds of a version, so it isn't displayed.
    [Theory]
    [InlineData("1.3.0.25", "1.3.0")]
    [InlineData("1.3", "1.3")]
    public async Task GetLatestRelease_FeedVersion_ReturnsAtMostThreeComponents(string feedVersion, string version)
    {
        await using var api = await TestApi.StartAsync();
        var feed = TestUpdateFeed.Document.Replace("1.1.0.188", feedVersion, StringComparison.Ordinal);
        api.UpdateFeed.Respond = _ => Task.FromResult(TestUpdateFeed.CreateResponse(Encoding.UTF8.GetBytes(feed)));

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        var actual = await response.ReadJsonAsync();
        Assert.Equal(version, actual.GetProperty("version").GetString());
    }

    [Fact]
    public async Task GetLatestRelease_PolicyDisablesTheCheck_Returns409WithUpdateCheckDisabledAndSendsNothing()
    {
        var policies = new ApplicationPolicies { UpdateCheckEnabled = false };
        await using var api = await TestApi.StartAsync(configureServices: services => services.AddSingleton(policies));

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.UpdateCheckDisabled), await response.ReadProblemCodeAsync());
        Assert.Null(api.UpdateFeed.RequestUri);
    }
}
