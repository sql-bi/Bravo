using Bravo.Core.PowerBI.Desktop;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.PowerBI.Desktop;

internal static class DesktopServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="DesktopReportProvider"/>. The program that runs the host must add an
    /// <see cref="IDesktopEngineClient"/> and an <see cref="IDesktopInstanceDiscovery"/>.
    /// </summary>
    public static IServiceCollection AddPowerBIDesktop(this IServiceCollection services)
    {
        services.AddSingleton<DesktopReportProvider>();

        return services;
    }
}
