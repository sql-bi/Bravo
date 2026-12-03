using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Tabular;
using Bravo.Core.Settings;
using Bravo.Desktop.Development;
using Bravo.Desktop.Hosting;
using Bravo.Desktop.Telemetry;
using Bravo.Desktop.WebView;
using Bravo.Platform.Windows.PowerBI.Tabular;
using Bravo.Platform.Windows.SingleInstance;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bravo.Desktop.Tests.Hosting;

// Each test stays on one thread: the instance ownership must be released by the thread that acquired it.
public sealed class DesktopHostTests : IDisposable
{
    private static readonly BuildIdentity s_identity = BuildIdentity.Development("1.1.0");

    private readonly TemporaryFolder _dataFolder = new();
    private readonly InstanceOwnership _ownership;
    private readonly IHost _host;

    public DesktopHostTests()
    {
        var id = Guid.NewGuid().ToString("N");
        var names = new InstanceNames($"Bravo.Tests.{id}", $"Bravo.Tests.{id}");
        _ownership = InstanceOwnership.TryAcquire(names, TimeSpan.Zero)
            ?? throw new InvalidOperationException("The instance of the test already has an owner.");

        _host = DesktopHost.Build(s_identity, _dataFolder.AsDataFolder(), DevelopmentOptions.None, ApplicationPolicies.None, _ownership, new SingleInstanceOptions(), _dataFolder.Log, TelemetrySession.Start());
    }

    public void Dispose()
    {
        _host.Dispose();
        _ownership.Dispose();
        _dataFolder.Dispose();
    }

    [Fact]
    public void Build_Lifetime_IsTheOneOfAWindowAndNotOfAConsole()
    {
        var lifetime = _host.Services.GetRequiredService<IHostLifetime>();

        Assert.IsType<DesktopHostLifetime>(lifetime);
    }

    [Fact]
    public void Build_ShutdownTimeout_IsFiveSeconds()
    {
        var options = _host.Services.GetRequiredService<IOptions<HostOptions>>().Value;

        Assert.Equal(TimeSpan.FromSeconds(5), options.ShutdownTimeout);
    }

    [Fact]
    public void Build_Logging_WritesToTheLogThatTheStartOpened()
    {
        var factory = _host.Services.GetRequiredService<ILoggerFactory>();

        Assert.Same(_dataFolder.Log.Factory, factory);
    }

    [Fact]
    public void Build_Logging_HasNoProviderThatNobodyAdded()
    {
        var providers = _host.Services.GetServices<ILoggerProvider>();

        Assert.Empty(providers);
    }

    [Fact]
    public void Build_Configuration_HasNoSourceThatReadsAFileOrTheEnvironment()
    {
        var configuration = (IConfigurationRoot)_host.Services.GetRequiredService<IConfiguration>();

        var providers = Flatten(configuration).ToList();

        Assert.NotEmpty(providers);
        Assert.All(providers, provider => Assert.IsType<MemoryConfigurationProvider>(provider));
    }

    [Fact]
    public void Build_Environment_IsProductionWhateverTheVariablesOfTheMachineSay()
    {
        var environment = _host.Services.GetRequiredService<IHostEnvironment>();

        Assert.Equal(Environments.Production, environment.EnvironmentName);
        Assert.Equal(AppContext.BaseDirectory, environment.ContentRootPath);
    }

    [Fact]
    public void Build_ObjectsCreatedBeforeTheHost_AreTheOnesTheServicesGet()
    {
        var services = _host.Services;

        Assert.Same(s_identity, services.GetRequiredService<BuildIdentity>());
        Assert.Same(_ownership, services.GetRequiredService<InstanceOwnership>());
    }

    [Fact]
    public void Build_DataOfTheWebView_IsInTheDataFolder()
    {
        var options = _host.Services.GetRequiredService<WebViewOptions>();

        Assert.Equal(_dataFolder.Combine("WebView2"), options.UserDataFolder);
    }

    // The host reads the settings file on first access, so the test can write the file before that.
    [Fact]
    public void Build_SettingsOfTheUser_AreTheFileOf1014InTheDataFolder()
    {
        File.WriteAllText(_dataFolder.Combine("usersettings.json"), """{ "theme": 2 }""");

        var settings = _host.Services.GetRequiredService<IUserSettingsStore>().Current;

        Assert.Equal(Theme.Dark, settings.Theme);
    }

    // No route opens a tabular session yet, so nothing else resolves the factory.
    [Fact]
    public void Build_TabularSessions_AreOpenedWithTheAnalysisServicesClientLibrary()
    {
        var factory = _host.Services.GetRequiredService<ITabularSessionFactory>();

        Assert.IsType<TabularSessionFactory>(factory);
    }

    // The web host configuration is a chained source of the application configuration.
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
