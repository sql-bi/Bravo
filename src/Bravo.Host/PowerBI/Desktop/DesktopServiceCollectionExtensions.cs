using Bravo.Core.PowerBI.Desktop;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.PowerBI.Desktop;

internal static class DesktopServiceCollectionExtensions
{
    /// <summary>
    /// Adds the access to Power BI Desktop. The program that runs the host must add an
    /// <see cref="IDesktopInstanceDiscovery"/>.
    /// </summary>
    public static IServiceCollection AddPowerBIDesktop(this IServiceCollection services)
    {
        services.AddSingleton<DesktopReportProvider>();

        return services;
    }
}
