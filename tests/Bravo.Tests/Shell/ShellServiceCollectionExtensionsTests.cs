using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Host;
using Bravo.Shell;
using Bravo.Tests.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bravo.Tests.Shell;

public sealed class ShellServiceCollectionExtensionsTests : IDisposable
{
    private readonly TemporaryFolder _dataFolder = new();

    public void Dispose()
    {
        _dataFolder.Dispose();
    }

    [Fact]
    public async Task AddShell_KeepsBrowserDataInDataFolder()
    {
        await using var host = await StartHostAsync();

        var options = host.Services.GetRequiredService<IOptions<MainFormOptions>>().Value;

        Assert.Equal(Path.Combine(_dataFolder.Path, "WebView2"), options.CreationProperties.UserDataFolder);
    }

    [Fact]
    public async Task AddShell_EnablesDeveloperToolsOnlyInDebugBuild()
    {
        await using var host = await StartHostAsync();

        var options = host.Services.GetRequiredService<IOptions<MainFormOptions>>().Value;

        var configuration = typeof(MainForm).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!;
        Assert.Equal(configuration.Configuration == "Debug", options.AreDeveloperToolsEnabled);
    }

    [Fact]
    public async Task AddShell_OpensPageOfHostWithApiKey()
    {
        await using var host = await StartHostAsync();

        var options = host.Services.GetRequiredService<IOptions<MainFormOptions>>().Value;

        var apiKey = host.Services.GetRequiredService<IOptions<BravoHostOptions>>().Value.ApiKey;
        Assert.Equal($"{host.Urls.Single()}/#key={apiKey}", options.PageAddress.AbsoluteUri);
    }

    private async Task<WebApplication> StartHostAsync()
    {
        var builder = new BravoHostBuilder(new BravoHostOptions
        {
            DataFolder = new DataFolder(_dataFolder.Path),
        });
        builder.Services.AddShell();
        var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);

        return host;
    }
}
