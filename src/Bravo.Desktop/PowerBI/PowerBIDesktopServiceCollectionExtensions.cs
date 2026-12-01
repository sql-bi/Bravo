using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Desktop.PowerBI;

internal static class PowerBIDesktopServiceCollectionExtensions
{
    public static IServiceCollection AddPowerBIDesktop(this IServiceCollection services)
    {
        services.AddSingleton<IDesktopReportSource, DesktopReportSource>();

        return services;
    }
}
