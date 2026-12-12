using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Bravo.Host.Hosting;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Bravo.Host.Tests.Hosting;

public sealed class ApplicationApiTests(BravoApplicationFixture fixture)
{
    private const string Route = "/api/application";

    [Fact]
    public async Task Get_ReturnsTheVersionAndTheCulture()
    {
        var application = await GetApplicationAsync(fixture.Client);

        Assert.False(string.IsNullOrEmpty(application.Version));
        Assert.Equal(CultureInfo.CurrentCulture.IetfLanguageTag, application.Culture);
        Assert.False(application.Debug);
    }

    [Fact]
    public async Task Get_InDevelopment_ReturnsDebug()
    {
        await using var app = await BravoApplicationFixture.StartApplicationAsync(new BravoApplicationOptions
        {
            EnvironmentName = Environments.Development,
        });
        using var client = BravoApplicationFixture.CreateClient(app, withToken: true);

        var application = await GetApplicationAsync(client);

        Assert.True(application.Debug);
    }

    private static async Task<ApplicationInfo> GetApplicationAsync(HttpClient client)
    {
        var application = await client.GetFromJsonAsync<ApplicationInfo>(Route, TestContext.Current.CancellationToken);

        Assert.NotNull(application);
        return application;
    }
}
