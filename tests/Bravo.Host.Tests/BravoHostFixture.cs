using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Bravo.Host.Tests;
using Microsoft.AspNetCore.Builder;
using Xunit;

[assembly: AssemblyFixture(typeof(BravoHostFixture))]

namespace Bravo.Host.Tests;

public sealed class BravoHostFixture : IAsyncLifetime
{
    private readonly WebApplication _host;

    public BravoHostFixture()
    {
        var options = new BravoHostOptions();
        _host = new BravoHostBuilder(options).Build();
        ApiKey = options.ApiKey;
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
    }

    public string ApiKey { get; }

    public HttpClient Client { get; } = new();

    public HttpClient AnonymousClient { get; } = new();

    public async ValueTask InitializeAsync()
    {
        await _host.StartAsync(TestContext.Current.CancellationToken);
        Client.BaseAddress = new Uri(_host.Urls.Single());
        AnonymousClient.BaseAddress = Client.BaseAddress;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        AnonymousClient.Dispose();
        await _host.StopAsync(TestContext.Current.CancellationToken);
        await _host.DisposeAsync();
    }
}
