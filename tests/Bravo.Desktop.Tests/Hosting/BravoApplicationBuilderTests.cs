using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bravo.Core.Hosting;
using Bravo.Core.Network;
using Bravo.Core.Policies;
using Bravo.Core.PowerBIService;
using Bravo.Core.Settings;
using Bravo.Core.Tabular;
using Bravo.Core.Updates;
using Bravo.Desktop.Hosting;
using Bravo.Desktop.Logging;
using Bravo.Desktop.Tests.Logging;
using Bravo.Desktop.WebView;
using Bravo.Platform.Windows.Activation;
using Bravo.Platform.Windows.Hosting;
using Bravo.Platform.Windows.Network;
using Bravo.Platform.Windows.Policies;
using Bravo.Platform.Windows.PowerBIService;
using Bravo.Platform.Windows.Settings;
using Bravo.Platform.Windows.Tabular;
using Bravo.Platform.Windows.Tests;
using Bravo.Platform.Windows.Tests.Activation;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;
using Microsoft.Extensions.Options;
using Microsoft.Win32;
using Xunit;

namespace Bravo.Desktop.Tests.Hosting;

public sealed class BravoApplicationBuilderTests : IDisposable
{
    private const string ApplicationCategory = "Bravo.Desktop.Tests.Hosting";
    private const string LibraryCategory = "Microsoft.AspNetCore.Tests";

    private readonly TemporaryDirectory _appData = new();
    private readonly BravoApplicationOptions _options = new() { EnvironmentName = Environments.Development };
    private readonly BravoApplicationBuilder _builder;
    private readonly BravoApplication _app;

    public BravoApplicationBuilderTests()
    {
        _builder = TestHost.CreateBuilder(_appData, _options);
        _app = _builder.Build();
    }

    public void Dispose()
    {
        _app.Dispose();
        _appData.Dispose();
    }

    [Fact]
    public void Build_Lifetime_IsNotTheConsoleLifetime()
    {
        var lifetime = _app.Services.GetRequiredService<IHostLifetime>();

        Assert.IsType<NullLifetime>(lifetime);
    }

    [Fact]
    public void Build_ShutdownTimeout_IsFiveSeconds()
    {
        var options = _app.Services.GetRequiredService<IOptions<HostOptions>>().Value;

        Assert.Equal(TimeSpan.FromSeconds(5), options.ShutdownTimeout);
    }

    // A development build has no Event Log provider, so the tests leave no entries in the Windows Event Log.
    [Fact]
    public void Build_Logging_HasOnlyTheProvidersThatTheBuilderAdds()
    {
        var providers = _app.Services.GetServices<ILoggerProvider>();

        Assert.Equal(
            ["Bravo.Api.Logging.MemoryLoggerProvider", "Bravo.Desktop.Logging.FileLoggerProvider"],
            providers.Select(provider => provider.GetType().FullName).Order());
    }

    [Fact]
    public void Build_LogFile_IsCreatedInTheLogsDirectoryOfTheDataDirectory()
    {
        var logFilePath = _app.Services.GetRequiredService<FileLoggerProvider>().LogFilePath;

        Assert.Equal(_appData.Combine("Logs"), Path.GetDirectoryName(logFilePath));
        Assert.True(File.Exists(logFilePath));
    }

    [Fact]
    public void Build_InformationFromTheApplication_IsLogged()
    {
        Log(ApplicationCategory, LogLevel.Information, "What the application did.");

        Assert.Contains($" Information - {ApplicationCategory}[0] What the application did.", ReadLogFile(), StringComparison.Ordinal);
    }

    // At the Information level, a library such as ASP.NET Core logs every request with its URL.
    [Fact]
    public void Build_InformationFromALibrary_IsNotLogged()
    {
        Log(LibraryCategory, LogLevel.Information, "A request started.");

        Assert.DoesNotContain("A request started.", ReadLogFile(), StringComparison.Ordinal);
    }

    [Fact]
    public void Build_WarningFromALibrary_IsLogged()
    {
        Log(LibraryCategory, LogLevel.Warning, "Something went wrong in a library.");

        Assert.Contains($" Warning - {LibraryCategory}[0] Something went wrong in a library.", ReadLogFile(), StringComparison.Ordinal);
    }

    // The builder isn't built, because a release build writes its warnings to the Windows Event Log on the
    // machine that runs the test.
    [Fact]
    public void CreateBuilder_ReleaseBuild_AddsTheEventLogProviderForWarningsAndErrors()
    {
        var builder = TestHost.CreateReleaseBuilder(_appData);

        using var services = builder.Services.BuildServiceProvider();
        var filter = services.GetRequiredService<IOptions<LoggerFilterOptions>>().Value;
        var factory = services.GetRequiredService<IOptions<LoggerFactoryOptions>>().Value;
        var rule = Assert.Single(filter.Rules, rule => rule.ProviderName == typeof(EventLogLoggerProvider).FullName);
        Assert.Contains(builder.Services, service => service.ImplementationType == typeof(EventLogLoggerProvider));
        Assert.Equal((null, LogLevel.Warning), (rule.CategoryName, rule.LogLevel));
        Assert.Equal(ActivityTrackingOptions.TraceId, factory.ActivityTrackingOptions);
    }

    [Fact]
    public void Build_Configuration_HasNoSourceThatReadsAFileOrTheEnvironment()
    {
        var configuration = (IConfigurationRoot)_app.Services.GetRequiredService<IConfiguration>();

        var providers = Flatten(configuration).ToList();

        Assert.NotEmpty(providers);
        Assert.All(providers, provider => Assert.IsType<MemoryConfigurationProvider>(provider));
    }

    [Fact]
    public void Build_HostEnvironment_AgreesWithTheApplicationEnvironment()
    {
        var hostEnvironment = _app.Services.GetRequiredService<IHostEnvironment>();

        Assert.Equal(_builder.Environment.EnvironmentName, hostEnvironment.EnvironmentName);
        Assert.Equal(BravoHostEnvironment.ApplicationName, hostEnvironment.ApplicationName);
        Assert.Equal(AppContext.BaseDirectory, hostEnvironment.ContentRootPath);
    }

    [Fact]
    public void Build_OptionsAndEnvironment_AreTheInstancesThatTheServicesGet()
    {
        Assert.Same(_options, _app.Services.GetRequiredService<BravoApplicationOptions>());
        Assert.Same(_builder.Environment, _app.Services.GetRequiredService<BravoHostEnvironment>());
    }

    [Fact]
    public void Build_AppInstance_IsTheInstanceThatTheServicesGet()
    {
        using var registered = new RegisteredAppInstance();
        using var appData = new TemporaryDirectory();
        using var app = TestHost.CreateBuilder(appData, instance: registered.Instance).Build();

        Assert.Same(registered.Instance, app.Services.GetRequiredService<AppInstance>());
    }

    [Fact]
    public void Build_InstallationReader_ReadsTheRegistry()
    {
        var reader = _app.Services.GetRequiredService<IInstallationReader>();

        Assert.IsType<RegistryInstallationReader>(reader);
    }

    // A user who upgrades from an earlier version keeps the settings in this file.
    [Fact]
    public void Build_UserSettings_AreReadFromTheSettingsFileInTheDataDirectory()
    {
        File.WriteAllText(_appData.Combine("usersettings.json"), """{ "theme": 2 }""");

        var store = _app.Services.GetRequiredService<IUserSettingsStore>();

        Assert.Same(_app.Services.GetRequiredService<FileUserSettingsStore>(), store);
        Assert.Equal(Theme.Dark, store.Current.Theme);
    }

    // A test never reads the policies that are deployed to the machine that runs it.
    [Fact]
    public void Build_DevelopmentBuildWithoutAPolicyKey_ReadsNoPolicies()
    {
        var options = _app.Services.GetRequiredService<IOptions<RegistryPolicyReaderOptions>>().Value;

        Assert.Empty(options.Keys);
        Assert.Equal(ApplicationPolicies.None, _app.Services.GetRequiredService<ApplicationPolicies>());
    }

    [Fact]
    public void Build_DevelopmentBuildWithAPolicyKey_ReadsThePoliciesFromThatKeyInCurrentUser()
    {
        using var registry = new TemporaryRegistryKey();
        using var appData = new TemporaryDirectory();
        registry.SetValue("Policies", "TelemetryEnabled", 0, RegistryValueKind.DWord);
        var options = new BravoApplicationOptions
        {
            EnvironmentName = Environments.Development,
            PolicyKeyName = registry.GetSubKeyName("Policies"),
        };
        using var app = TestHost.CreateBuilder(appData, options).Build();

        var keys = app.Services.GetRequiredService<IOptions<RegistryPolicyReaderOptions>>().Value.Keys;
        var policies = app.Services.GetRequiredService<ApplicationPolicies>();

        Assert.Equal([registry.GetPolicyKey("Policies")], keys);
        Assert.Equal(new ApplicationPolicies { TelemetryEnabled = false }, policies);
    }

    // The builder isn't built, and the policies aren't resolved, because a release build reads the policies
    // that are deployed to the machine that runs the test.
    [Fact]
    public void CreateBuilder_ReleaseBuild_ReadsThePoliciesFromTheDefaultKeys()
    {
        var builder = TestHost.CreateReleaseBuilder(_appData);

        using var services = builder.Services.BuildServiceProvider();
        var options = services.GetRequiredService<IOptions<RegistryPolicyReaderOptions>>().Value;

        Assert.Equal(new RegistryPolicyReaderOptions().Keys, options.Keys);
    }

    // Proxy credentials that a user stored with an earlier version are under this name, so it must never
    // change. The builder isn't built, as in the previous test.
    [Fact]
    public void CreateBuilder_ReleaseBuild_StoresTheProxyCredentialsUnderTheReleasedTargetName()
    {
        var builder = TestHost.CreateReleaseBuilder(_appData);

        using var services = builder.Services.BuildServiceProvider();
        var options = services.GetRequiredService<IOptions<WindowsProxyCredentialStoreOptions>>().Value;

        Assert.Equal("Bravo for Power BI/proxy", options.TargetName);
    }

    // TestHost adds a substitute for the store, which is the one that services get. The registration that the
    // application adds is still there. Creating the store doesn't read Windows Credential Manager.
    [Fact]
    public void Build_ProxyCredentialStore_IsBackedByWindowsCredentialManager()
    {
        var stores = _app.Services.GetServices<IProxyCredentialStore>();

        Assert.Contains(stores, store => store is WindowsProxyCredentialStore);
    }

    // TestHost adds a substitute for the sign-in client, which is the one that services get. The registration that
    // the application adds is still there. Creating the client doesn't open the token cache or show a window.
    [Fact]
    public void Build_EntraSignInClient_UsesTheMicrosoftAuthenticationLibrary()
    {
        var clients = _app.Services.GetServices<IEntraSignInClient>();

        Assert.Contains(clients, client => client is MsalSignInClient);
    }

    // No route takes the factory yet, so nothing else resolves it. Creating it opens no connection.
    [Fact]
    public void Build_TabularConnectionFactory_UsesTheAnalysisServicesClientLibrary()
    {
        var factory = _app.Services.GetRequiredService<ITabularConnectionFactory>();

        Assert.IsType<TabularConnectionFactory>(factory);
    }

    // A development build never reads or replaces the installed application's proxy credentials.
    [Fact]
    public void Build_DevelopmentBuild_StoresTheProxyCredentialsUnderItsOwnTargetName()
    {
        var options = _app.Services.GetRequiredService<IOptions<WindowsProxyCredentialStoreOptions>>().Value;

        Assert.Equal("Bravo for Power BI (development)/proxy", options.TargetName);
    }

    [Fact]
    public void Build_WebView2UserDataFolder_IsInTheDataDirectory()
    {
        var options = _app.Services.GetRequiredService<IOptions<WebViewOptions>>().Value;

        Assert.Equal(_appData.Combine("WebView2"), options.UserDataFolder);
    }

    [Fact]
    public void Build_HostPage_IsIndexHtmlInTheWwwrootDirectoryOfTheApplication()
    {
        var options = _app.Services.GetRequiredService<IOptions<WebViewOptions>>().Value;

        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html"), options.HostPage);
    }

    // DevTools and the browser accelerator keys, such as F12, are for developers.
    [Fact]
    public void Build_DevelopmentBuild_EnablesTheDeveloperTools()
    {
        var options = _app.Services.GetRequiredService<IOptions<WebViewOptions>>().Value;

        Assert.True(options.AreDevToolsEnabled);
    }

    [Fact]
    public void Build_DevelopmentBuild_UsesTheInstalledWebView2Runtime()
    {
        var options = _app.Services.GetRequiredService<IOptions<WebViewOptions>>().Value;

        Assert.Null(options.BrowserExecutableFolder);
    }

    [Fact]
    public void Build_BrowserExecutableFolderOption_IsTheFolderOfTheWebView2Runtime()
    {
        using var appData = new TemporaryDirectory();
        var options = new BravoApplicationOptions
        {
            EnvironmentName = Environments.Development,
            BrowserExecutableFolder = @"C:\Tests\runtime",
        };
        using var app = TestHost.CreateBuilder(appData, options).Build();

        var webViewOptions = app.Services.GetRequiredService<IOptions<WebViewOptions>>().Value;

        Assert.Equal(@"C:\Tests\runtime", webViewOptions.BrowserExecutableFolder);
    }

    // The builder isn't built, as in the other release build tests.
    [Fact]
    public void CreateBuilder_ReleaseBuild_DisablesTheDeveloperTools()
    {
        var builder = TestHost.CreateReleaseBuilder(_appData);

        using var services = builder.Services.BuildServiceProvider();
        var options = services.GetRequiredService<IOptions<WebViewOptions>>().Value;

        Assert.False(options.AreDevToolsEnabled);
    }

    // Every installed version reads the update feed at this URL, so it must never change. The builder isn't
    // built, and nothing is sent to the update feed.
    [Fact]
    public void CreateBuilder_ReleaseBuild_ReadsTheUpdateFeedOfTheReleases()
    {
        var builder = TestHost.CreateReleaseBuilder(_appData);

        using var services = builder.Services.BuildServiceProvider();
        var options = services.GetRequiredService<IOptions<UpdateCheckOptions>>().Value;

        Assert.Equal(new Uri("https://bravorelease.blob.core.windows.net/bravo-public/currentversion.json"), options.FeedAddress);
    }

    // No test reads the update feed of the releases, and neither does a developer who runs a development build.
    [Fact]
    public void Build_DevelopmentBuildWithoutTheUpdateFeedOption_HasNoUpdateFeed()
    {
        var options = _app.Services.GetRequiredService<IOptions<UpdateCheckOptions>>().Value;

        Assert.Null(options.FeedAddress);
    }

    [Fact]
    public void Build_UpdateFeedOption_IsTheUpdateFeed()
    {
        using var appData = new TemporaryDirectory();
        var options = new BravoApplicationOptions
        {
            EnvironmentName = Environments.Development,
            UpdateFeedAddress = new Uri("http://127.0.0.1:8099/currentversion.json"),
        };
        using var app = TestHost.CreateBuilder(appData, options).Build();

        var updateCheckOptions = app.Services.GetRequiredService<IOptions<UpdateCheckOptions>>().Value;

        Assert.Equal(new Uri("http://127.0.0.1:8099/currentversion.json"), updateCheckOptions.FeedAddress);
    }

    // A development build doesn't read the installed application's registry value that hides the version.
    [Fact]
    public void Build_DevelopmentBuild_ShowsTheVersionInTheTitle()
    {
        var options = _app.Services.GetRequiredService<IOptions<MainFormOptions>>().Value;

        Assert.True(options.ShowVersion);
    }

    // Data Protection loads its key ring when the host starts, which reads a key directory in the user profile
    // and creates a key there. The application doesn't protect any data with it.
    [Fact]
    public void CreateBuilder_Services_DoNotIncludeDataProtection()
    {
        Assert.DoesNotContain(_builder.Services, service => service.ServiceType == typeof(IDataProtectionProvider));
    }

    private void Log(string category, LogLevel level, string message)
    {
        var logger = _app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(category);
        logger.Log(level, default, message, null, (state, _) => state);
    }

    private string ReadLogFile()
    {
        return LogFile.ReadAllText(_app.Services.GetRequiredService<FileLoggerProvider>().LogFilePath!);
    }

    // The web host configuration is a chained source in the application configuration.
    private static IEnumerable<IConfigurationProvider> Flatten(IConfigurationRoot configuration)
    {
        foreach (var provider in configuration.Providers)
        {
            if (provider is ChainedConfigurationProvider { Configuration: IConfigurationRoot chained })
            {
                foreach (var inner in Flatten(chained))
                {
                    yield return inner;
                }
            }
            else
            {
                yield return provider;
            }
        }
    }
}
