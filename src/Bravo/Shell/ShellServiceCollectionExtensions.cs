using Bravo.Core;
using Bravo.Core.Settings;
using Bravo.Host;
using Bravo.Host.WebUI;
using Bravo.Platform.Windows.SingleInstance;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bravo.Shell;

internal static class ShellServiceCollectionExtensions
{
    /// <summary>
    /// Adds Bravo's window. The program must also add an <see cref="ApplicationInstance"/>.
    /// </summary>
    public static IServiceCollection AddShell(this IServiceCollection services)
    {
        // The file picker shows its dialog in front of the same window.
        services.AddSingleton<MainForm>();
        services.AddTransient<MainFormContext>();
        services.AddOptions<MainFormOptions>()
            .Configure<DataFolder, IServer, IOptions<BravoHostOptions>, UserSettingsFile>(ConfigureMainForm);

        return services;
    }

    private static void ConfigureMainForm(
        MainFormOptions options,
        DataFolder dataFolder,
        IServer server,
        IOptions<BravoHostOptions> hostOptions,
        UserSettingsFile settingsFile)
    {
        var theme = settingsFile.Read().Settings.Theme;

#if DEBUG
        options.AreDeveloperToolsEnabled = true;
#endif
        // By default, WebView2 keeps its data next to Bravo.exe, where an installed application can't write.
        options.CreationProperties.UserDataFolder = dataFolder.GetPath("WebView2");
        options.PageAddress = server.GetWebUIAddress(hostOptions.Value.ApiKey, theme);
        options.Theme = theme;
    }
}
