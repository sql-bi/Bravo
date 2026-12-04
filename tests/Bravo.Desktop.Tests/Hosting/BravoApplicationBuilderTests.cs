using System;
using System.Collections.Generic;
using System.Linq;
using Bravo.Core.Hosting;
using Bravo.Desktop.Hosting;
using Bravo.Platform.Windows.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bravo.Desktop.Tests.Hosting;

public sealed class BravoApplicationBuilderTests : IDisposable
{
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

    [Fact]
    public void Build_Logging_HasNoProviderThatTheBuilderDidNotAdd()
    {
        var providers = _app.Services.GetServices<ILoggerProvider>();

        Assert.Empty(providers);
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
    public void Build_InstallationReader_ReadsTheRegistry()
    {
        var reader = _app.Services.GetRequiredService<IInstallationReader>();

        Assert.IsType<RegistryInstallationReader>(reader);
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
