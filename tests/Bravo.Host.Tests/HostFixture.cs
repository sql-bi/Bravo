using System.Net.Http.Headers;
using Bravo.Host.Hosting;
using Bravo.Host.Tests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Xunit;

[assembly: AssemblyFixture(typeof(HostFixture))]

namespace Bravo.Host.Tests;

public sealed class HostFixture : IAsyncLifetime
{
    public const string FailingRoute = "/api/failing-route";

    public const string BadRequestRoute = "/api/bad-request-route";

    public const string FailureMessage = "The failing route failed.";

    internal BravoApplication App { get; private set; } = null!;

    public HttpClient Client { get; private set; } = null!;

    public HttpClient AnonymousClient { get; private set; } = null!;

    public string Token => App.ConnectionInfo.Token;

    public async ValueTask InitializeAsync()
    {
        App = BravoApplication.CreateBuilder([]).Build();
        App.Endpoints.MapGet(FailingRoute, string () => throw new InvalidOperationException(FailureMessage));
        App.Endpoints.MapGet(BadRequestRoute, string () => throw new BadHttpRequestException(FailureMessage));
        await App.StartAsync(TestContext.Current.CancellationToken);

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

    internal static async Task<BravoApplication> StartHostAsync(params string[] args)
    {
        var app = BravoApplication.CreateBuilder(args).Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    internal static HttpClient CreateClient(BravoApplication app, bool withToken)
    {
        var connection = app.ConnectionInfo;
        var client = new HttpClient
        {
            BaseAddress = new Uri(connection.Address),
        };

        if (withToken)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", connection.Token);
        }

        return client;
    }
}
