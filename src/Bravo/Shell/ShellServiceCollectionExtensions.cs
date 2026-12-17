using System;
using System.IO;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Shell;

internal static class ShellServiceCollectionExtensions
{
    public static IServiceCollection AddShell(this IServiceCollection services)
    {
        services.AddTransient<MainForm>();
        services.Configure<MainFormOptions>(options =>
        {
            // By default, WebView2 keeps its data next to Bravo.exe, where an installed application can't write.
            options.CreationProperties.UserDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Bravo",
                "WebView2");
#if DEBUG
            options.AreDeveloperToolsEnabled = true;
#endif
        });

        return services;
    }
}
