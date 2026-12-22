using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Bravo.Host;
using Bravo.Shell;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bravo.Tests.Shell;

public sealed class ShellServiceCollectionExtensionsTests
{
    [Fact]
    public async Task AddShell_KeepsBrowserDataInLocalApplicationData()
    {
        await using var host = await StartHostAsync();

        var options = host.Services.GetRequiredService<IOptions<MainFormOptions>>().Value;

        var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.Equal(
            Path.Combine(localApplicationData, "Bravo", "WebView2"),
            options.CreationProperties.UserDataFolder);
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

    private static async Task<WebApplication> StartHostAsync()
    {
        var builder = BravoHost.CreateBuilder();
        builder.Services.AddShell();
        var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);

        return host;
    }
}
