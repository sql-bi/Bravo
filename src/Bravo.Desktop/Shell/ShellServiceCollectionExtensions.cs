using Bravo.Core.Browser;
using Bravo.Core.Files;
using Bravo.Desktop.Files;
using Bravo.Platform.Windows.Browser;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Desktop.Shell;

internal static class ShellServiceCollectionExtensions
{
    /// <summary>
    /// Registers the main window, the services that run it and reach it, the dialog that asks the user for a file,
    /// and <see cref="IBrowserLauncher"/>.
    /// </summary>
    public static IServiceCollection AddShell(this IServiceCollection services, BuildIdentity identity)
    {
        // The only registration of BuildIdentity: every service that takes it as a dependency gets this instance.
        services.AddSingleton(identity);
        services.AddSingleton<ShellExit>();
        services.AddSingleton<ISystemAppMode, RegistrySystemAppMode>();
        services.AddSingleton<IWindowTitleSettings, RegistryWindowTitleSettings>();
        services.AddSingleton<IMainWindow, MainWindow>();
        services.AddSingleton<MainWindowDispatcher>();
        services.AddSingleton<MainWindowRunner>();
        services.AddSingleton<IFileChooser, FileChooserDialog>();
        services.AddSingleton<IBrowserLauncher, DefaultBrowserLauncher>();

        return services;
    }
}
