using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Startup;
using Bravo.Core.Telemetry;
using Bravo.Host.Tests;
using Bravo.Tests.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

[assembly: AssemblyFixture(typeof(BravoHostFixture))]

namespace Bravo.Host.Tests;

public sealed class BravoHostFixture : IAsyncLifetime
{
    private readonly TemporaryFolder _dataFolder = new();
    private readonly WebApplication _host;

    public BravoHostFixture()
        : this(policyReader: null, instanceDiscovery: null, engineClient: null, startupArguments: null)
    {
    }

    private BravoHostFixture(
        IPolicyReader? policyReader,
        IDesktopInstanceDiscovery? instanceDiscovery,
        IDesktopEngineClient? engineClient,
        StartupArguments? startupArguments)
    {
        var options = new BravoHostOptions
        {
            DataFolder = new DataFolder(_dataFolder.Path),
        };
        var builder = new BravoHostBuilder(options);
        builder.Services.AddSingleton(engineClient ?? new NullDesktopEngineClient());
        builder.Services.AddSingleton<IInstallationSettings, NullInstallationSettings>();
        builder.Services.AddSingleton(policyReader ?? new NullPolicyReader());
        builder.Services.AddSingleton(instanceDiscovery ?? new NullDesktopInstanceDiscovery());
        builder.Services.AddSingleton(startupArguments ?? StartupArguments.None);
        _host = builder.Build();
        ApiKey = options.ApiKey;
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
    }

    public string ApiKey { get; }

    public HttpClient Client { get; } = new();

    public HttpClient AnonymousClient { get; } = new();

    public string SettingsPath => Path.Combine(_dataFolder.Path, "usersettings.json");

    /// <summary>
    /// Starts a dedicated host for a test that needs policies, Power BI Desktop instances or startup arguments.
    /// </summary>
    internal static async Task<BravoHostFixture> StartAsync(
        IPolicyReader? policyReader = null,
        IDesktopInstanceDiscovery? instanceDiscovery = null,
        IDesktopEngineClient? engineClient = null,
        StartupArguments? startupArguments = null)
    {
        var fixture = new BravoHostFixture(policyReader, instanceDiscovery, engineClient, startupArguments);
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
