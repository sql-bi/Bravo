using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Telemetry;
using Bravo.Host.Tests;
using Bravo.Tests.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

[assembly: AssemblyFixture(typeof(BravoHostFixture))]

namespace Bravo.Host.Tests;

public sealed class BravoHostFixture : IAsyncLifetime
{
    private readonly TemporaryFolder _dataFolder = new();
    private readonly WebApplication _host;

    public BravoHostFixture()
        : this(policyReader: null, instanceDiscovery: null)
    {
    }

    private BravoHostFixture(IPolicyReader? policyReader, IDesktopInstanceDiscovery? instanceDiscovery)
    {
        var options = new BravoHostOptions
        {
            DataFolder = new DataFolder(_dataFolder.Path),
        };
        var builder = new BravoHostBuilder(options);
        builder.Services.AddSingleton<IInstallationSettings, NullInstallationSettings>();
        builder.Services.AddSingleton(policyReader ?? new NullPolicyReader());
        builder.Services.AddSingleton(instanceDiscovery ?? new NullDesktopInstanceDiscovery());
        _host = builder.Build();
        ApiKey = options.ApiKey;
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
    }

    public string ApiKey { get; }

    public HttpClient Client { get; } = new();

    public HttpClient AnonymousClient { get; } = new();

    public JsonSerializerOptions SerializerOptions =>
        _host.Services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;

    public string SettingsPath => Path.Combine(_dataFolder.Path, "usersettings.json");

    /// <summary>
    /// Starts a host of its own for a test that needs policies or instances of Power BI Desktop.
    /// </summary>
    internal static async Task<BravoHostFixture> StartAsync(
        IPolicyReader? policyReader = null,
        IDesktopInstanceDiscovery? instanceDiscovery = null)
    {
        var fixture = new BravoHostFixture(policyReader, instanceDiscovery);
        await fixture.InitializeAsync();

        return fixture;
    }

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
        _dataFolder.Dispose();
    }
}
