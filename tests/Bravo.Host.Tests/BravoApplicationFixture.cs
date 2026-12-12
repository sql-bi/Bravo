using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Bravo.Host.Hosting;
using Bravo.Host.Tests;
using Xunit;

[assembly: AssemblyFixture(typeof(BravoApplicationFixture))]

namespace Bravo.Host.Tests;

public sealed class BravoApplicationFixture : IAsyncLifetime
{
    public const string AnyApiRoute = "/api/application";

    public BravoApplication App { get; private set; } = null!;

    public HttpClient Client { get; private set; } = null!;

    public HttpClient AnonymousClient { get; private set; } = null!;

    public static async Task<BravoApplication> StartApplicationAsync(BravoApplicationOptions? options = null)
    {
        var app = BravoApplication.CreateBuilder(options ?? new BravoApplicationOptions()).Build();
        app.Endpoints.MapTestApi();

        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    public static HttpClient CreateClient(BravoApplication app, bool withToken)
    {
        var client = new HttpClient
        {
            BaseAddress = app.Address,
        };

        if (withToken)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", app.ApiToken);
        }

        return client;
    }

    public async ValueTask InitializeAsync()
    {
        App = await StartApplicationAsync();
        Client = CreateClient(App, withToken: true);
        AnonymousClient = CreateClient(App, withToken: false);
    }

    public async ValueTask DisposeAsync()
    {
        Client?.Dispose();
        AnonymousClient?.Dispose();

        if (App is not null)
        {
            await App.DisposeAsync();
        }
    }
}
