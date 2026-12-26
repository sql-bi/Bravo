using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.PowerBI.Desktop;

internal static class DesktopServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="DesktopReportProvider"/> and <see cref="DesktopFileOpener"/>. The program that runs the host
    /// must add an <see cref="IDesktopEngineClient"/>, an <see cref="IDesktopInstanceDiscovery"/>, an
    /// <see cref="IDesktopLauncher"/> and an <see cref="IFilePicker"/>.
    /// </summary>
    public static IServiceCollection AddPowerBIDesktop(this IServiceCollection services)
    {
        services.AddSingleton<DesktopFileOpener>();
        services.AddSingleton<DesktopReportProvider>();
        services.AddSingleton<PickedFiles>();

        return services;
    }
}
