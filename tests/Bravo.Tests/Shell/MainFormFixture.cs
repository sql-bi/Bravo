using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.AnalysisServices.Servers;
using Bravo.Core.Files;
using Bravo.Core.Links;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Settings;
using Bravo.Core.Startup;
using Bravo.Core.Telemetry;
using Bravo.Dialogs;
using Bravo.Host;
using Bravo.Shell;
using Bravo.Tests.Fakes;
using Bravo.Tests.Shared;
using Bravo.WebView;
using Dax.Formatter;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bravo.Tests.Shell;

public sealed class MainFormFixture : IAsyncLifetime
{
    private readonly string _dataFolder;
    private readonly WebApplication _host;
    private readonly UserDataFolders _userDataFolders = new();

    public MainFormFixture()
        : this(policyReader: null)
    {
    }

    private MainFormFixture(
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
        _dataFolder = _userDataFolders.Create();
        var builder = new BravoHostBuilder(new BravoHostOptions
        {
            DataFolder = new DataFolder(_dataFolder),
        });
        builder.Services.AddShell();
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
        _host = builder.Build();
        Start(arguments ?? CommandLineArguments.None);
    }

    public Uri Address { get; private set; } = null!;

    public string ApiKey => _host.Services.GetRequiredService<IOptions<BravoHostOptions>>().Value.ApiKey;

    /// <summary>
    /// The host's settings file. Write it before creating a window, which reads it.
    /// </summary>
    public string SettingsPath => Path.Combine(_dataFolder, "usersettings.json");

    /// <summary>
    /// The host's own access to its settings file. A test that reads the file through it never meets a save that is
    /// still in progress.
    /// </summary>
    internal UserSettingsFile SettingsFile => _host.Services.GetRequiredService<UserSettingsFile>();

    /// <summary>
    /// Starts a dedicated host for a test that needs policies, Power BI Desktop instances or command-line arguments.
    /// </summary>
    internal static async Task<MainFormFixture> StartAsync(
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
        var fixture = new MainFormFixture(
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
    /// Simulates the user starting Bravo, for the first time or again.
    /// </summary>
    internal void Start(CommandLineArguments arguments, string? reportName = null)
    {
        _host.Services.GetRequiredService<StartupQueue>().Enqueue(new StartupRequest(arguments, reportName));
    }

    public string CreateUserDataFolder()
    {
        return _userDataFolders.Create();
    }

    /// <summary>
    /// Creates a window that shows the page of the fixture's host and keeps the browser's data in a folder of its own.
    /// </summary>
    internal MainForm CreateWindow(IDialogService? dialogService = null, Action<MainFormOptions>? configure = null)
    {
        // Unlike IOptions, the factory reads the settings file again for every window.
        var optionsFactory = _host.Services.GetRequiredService<IOptionsFactory<MainFormOptions>>();
        var options = optionsFactory.Create(Options.DefaultName);
        // A Debug build turns these on.
        options.AreDeveloperToolsEnabled = false;
        options.CreationProperties.UserDataFolder = CreateUserDataFolder();
        configure?.Invoke(options);

        return new MainForm(Options.Create(options), dialogService ?? new FakeDialogService());
    }

    /// <summary>
    /// Runs a test on the UI thread, in a new window that shows the home page.
    /// </summary>
    internal Task RunOnHomePageAsync(Func<WebViewControl, Task> test)
    {
        return UIThread.RunAsync(async () =>
        {
            using var window = CreateWindow();

            await test(await window.ShowHomePageAsync());
        });
    }

    public async ValueTask InitializeAsync()
    {
        await _host.StartAsync(TestContext.Current.CancellationToken);
        Address = new Uri(_host.Urls.Single());
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync(TestContext.Current.CancellationToken);
        await _host.DisposeAsync();
        await _userDataFolders.DeleteAsync();
    }
}
