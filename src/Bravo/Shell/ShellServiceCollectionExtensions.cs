using Bravo.Core;
using Bravo.Core.Settings;
using Bravo.Host;
using Bravo.Host.WebUI;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bravo.Shell;

internal static class ShellServiceCollectionExtensions
{
    public static IServiceCollection AddShell(this IServiceCollection services)
    {
        services.AddTransient<MainForm>();
        services.AddOptions<MainFormOptions>()
            .Configure<DataFolder, IServer, IOptions<BravoHostOptions>, UserSettingsFile>(
                (options, dataFolder, server, hostOptions, settingsFile) =>
                {
                    var theme = settingsFile.Read().Settings.Theme;

#if DEBUG
                    options.AreDeveloperToolsEnabled = true;
#endif
                    // By default, WebView2 keeps its data next to Bravo.exe, where an installed application can't write.
                    options.CreationProperties.UserDataFolder = dataFolder.GetPath("WebView2");
                    options.PageAddress = server.GetWebUIAddress(hostOptions.Value.ApiKey, theme);
                    options.Theme = theme;
                });

        return services;
    }
}
