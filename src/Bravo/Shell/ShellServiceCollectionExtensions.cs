using System;
using System.IO;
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
        services.AddOptions<MainFormOptions>().Configure<IServer, IOptions<BravoHostOptions>>(
            (options, server, hostOptions) =>
            {
#if DEBUG
                options.AreDeveloperToolsEnabled = true;
#endif
                // By default, WebView2 keeps its data next to Bravo.exe, where an installed application can't write.
                options.CreationProperties.UserDataFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Bravo",
                    "WebView2");
                options.PageAddress = server.GetWebUIAddress(hostOptions.Value.ApiKey);
            });

        return services;
    }
}
