using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Settings;
using Bravo.Dialogs;
using Bravo.Host;
using Bravo.Shell;
using Bravo.Tests.Fakes;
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
    public Task AddShell_OpensSignInInFrontOfBravo() => UIThread.RunAsync(async () =>
    {
        await using var host = await StartHostAsync();
        var mainWindow = host.Services.GetRequiredService<MainForm>().Handle;
        var options = host.Services.GetRequiredService<IOptions<ServiceAuthenticatorOptions>>().Value;

        // The sign-in library calls it on a thread of its own.
        var parentWindow = await Task.Run(options.GetParentWindow, TestContext.Current.CancellationToken);

        Assert.Equal(mainWindow, parentWindow);
    });

    [Fact]
    public async Task AddShell_OpensPageOfHostWithApiKeyAndTheme()
    {
        await using var host = await StartHostAsync();
        var settingsFile = host.Services.GetRequiredService<UserSettingsFile>();
        settingsFile.Save(new UserSettings
        {
            Theme = Theme.Dark,
        });

        var options = host.Services.GetRequiredService<IOptions<MainFormOptions>>().Value;

        var apiKey = host.Services.GetRequiredService<IOptions<BravoHostOptions>>().Value.ApiKey;
        Assert.Equal($"{host.Urls.Single()}/#key={apiKey}&theme=dark", options.PageAddress.AbsoluteUri);
        Assert.Equal(Theme.Dark, options.Theme);
    }

    private async Task<WebApplication> StartHostAsync()
    {
        var builder = new BravoHostBuilder(new BravoHostOptions
        {
            DataFolder = new DataFolder(_dataFolder.Path),
        });
        builder.Services.AddShell();
        builder.Services.AddSingleton<IDialogService, FakeDialogService>();
        var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);

        return host;
    }
}
