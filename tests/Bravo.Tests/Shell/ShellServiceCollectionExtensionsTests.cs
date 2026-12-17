using System;
using System.IO;
using System.Reflection;
using Bravo.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bravo.Tests.Shell;

public sealed class ShellServiceCollectionExtensionsTests
{
    [Fact]
    public void AddShell_KeepsBrowserDataInLocalApplicationData()
    {
        var options = GetOptions();

        var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.Equal(
            Path.Combine(localApplicationData, "Bravo", "WebView2"),
            options.CreationProperties.UserDataFolder);
    }

    [Fact]
    public void AddShell_EnablesDeveloperToolsOnlyInDebugBuild()
    {
        var options = GetOptions();

        var configuration = typeof(MainForm).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!;
        Assert.Equal(configuration.Configuration == "Debug", options.AreDeveloperToolsEnabled);
    }

    private static MainFormOptions GetOptions()
    {
        var services = new ServiceCollection();
        services.AddShell();
        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<MainFormOptions>>().Value;
    }
}
