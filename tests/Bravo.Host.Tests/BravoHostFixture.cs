using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.AnalysisServices.Servers;
using Bravo.Core.Files;
using Bravo.Core.Links;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Startup;
using Bravo.Core.Telemetry;
using Bravo.Host.Tests;
using Bravo.Tests.Shared;
using Dax.Formatter;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Xunit;

[assembly: AssemblyFixture(typeof(BravoHostFixture))]

namespace Bravo.Host.Tests;

public sealed class BravoHostFixture : IAsyncLifetime
{
    private readonly TemporaryFolder _dataFolder = new();
    private readonly WebApplication _host;

    public BravoHostFixture()
        : this(policyReader: null)
    {
    }

    private BravoHostFixture(
        IPolicyReader? policyReader = null,
        IDesktopInstanceDiscovery? instanceDiscovery = null,
        IDesktopEngineClient? engineClient = null,
        IFilePicker? filePicker = null,
        IDesktopLauncher? launcher = null,
        IDaxFormatterClient? daxFormatterClient = null,
        IBrowserLauncher? browserLauncher = null,
        IFileLauncher? fileLauncher = null,
        IServiceAuthenticator? serviceAuthenticator = null,
        IServiceEngineClient? serviceEngineClient = null,
        FakeServiceHandler? serviceHandler = null,
        IAnalysisServicesEngineClient? analysisServicesEngineClient = null,
        CommandLineArguments? arguments = null)
    {
        var options = new BravoHostOptions
        {
            DataFolder = new DataFolder(_dataFolder.Path),
        };
        var builder = new BravoHostBuilder(options);
        builder.Services.AddSingleton(analysisServicesEngineClient ?? new FakeAnalysisServicesEngineClient());
        builder.Services.AddSingleton(browserLauncher ?? new FakeBrowserLauncher());
        builder.Services.AddSingleton(daxFormatterClient ?? new FakeDaxFormatterClient());
        builder.Services.AddSingleton(engineClient ?? new NullDesktopEngineClient());
        builder.Services.AddSingleton(fileLauncher ?? new FakeFileLauncher());
        builder.Services.AddSingleton(filePicker ?? new NullFilePicker());
        builder.Services.AddSingleton(launcher ?? new NullDesktopLauncher());
        builder.Services.AddSingleton<IInstallationSettings, NullInstallationSettings>();
        builder.Services.AddSingleton(policyReader ?? new NullPolicyReader());
        builder.Services.AddSingleton(instanceDiscovery ?? new NullDesktopInstanceDiscovery());
        builder.Services.AddSingleton<IServiceAccountProtector, NullServiceAccountProtector>();
        builder.Services.AddSingleton(serviceAuthenticator ?? new NullServiceAuthenticator());
        builder.Services.AddSingleton(serviceEngineClient ?? new FakeServiceEngineClient());
        builder.Services.ConfigureHttpClientDefaults(
            client => client.ConfigurePrimaryHttpMessageHandler(() => serviceHandler ?? new FakeServiceHandler()));
        // Retry requests as Bravo does, but without a delay.
        builder.Services.PostConfigure<HttpRetryStrategyOptions>(retry => retry.Delay = TimeSpan.Zero);
        _host = builder.Build();
        Start(arguments ?? CommandLineArguments.None);
        ApiKey = options.ApiKey;
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
    }

    public string ApiKey { get; }

    public HttpClient Client { get; } = new();

    public HttpClient AnonymousClient { get; } = new();

    public string SettingsPath => Path.Combine(_dataFolder.Path, "usersettings.json");

    /// <summary>
    /// Starts a dedicated host for a test that needs policies, Power BI Desktop instances or command-line arguments.
    /// </summary>
    internal static async Task<BravoHostFixture> StartAsync(
        IPolicyReader? policyReader = null,
        IDesktopInstanceDiscovery? instanceDiscovery = null,
        IDesktopEngineClient? engineClient = null,
        IFilePicker? filePicker = null,
        IDesktopLauncher? launcher = null,
        IDaxFormatterClient? daxFormatterClient = null,
        IBrowserLauncher? browserLauncher = null,
        IFileLauncher? fileLauncher = null,
        IServiceAuthenticator? serviceAuthenticator = null,
        IServiceEngineClient? serviceEngineClient = null,
        FakeServiceHandler? serviceHandler = null,
        IAnalysisServicesEngineClient? analysisServicesEngineClient = null,
        CommandLineArguments? arguments = null)
    {
        var fixture = new BravoHostFixture(
            policyReader,
            instanceDiscovery,
            engineClient,
            filePicker,
            launcher,
            daxFormatterClient,
            browserLauncher,
            fileLauncher,
            serviceAuthenticator,
            serviceEngineClient,
            serviceHandler,
            analysisServicesEngineClient,
            arguments);
        await fixture.InitializeAsync();

        return fixture;
    }

    /// <summary>
    /// Signs in to the fake Power BI service. The host needs a <see cref="FakeServiceAuthenticator"/>.
    /// </summary>
    internal async Task SignInAsync()
    {
        using var response = await Client.PostAsJsonAsync(
            "/api/power-bi/service/account/sign-in",
            new { email = "user@contoso.com", cloudName = "GlobalCloud" },
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Simulates the user starting Bravo, for the first time or again.
    /// </summary>
    internal void Start(CommandLineArguments arguments, string? reportName = null)
    {
        _host.Services.GetRequiredService<StartupQueue>().Enqueue(new StartupRequest(arguments, reportName));
    }

    public Task StopAsync()
    {
        return _host.StopAsync(TestContext.Current.CancellationToken);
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
        await StopAsync();
        await _host.DisposeAsync();
        _dataFolder.Dispose();
    }
}
