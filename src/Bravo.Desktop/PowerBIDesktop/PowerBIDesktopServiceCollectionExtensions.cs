using System;
using Bravo.Core.PowerBIDesktop;
using Bravo.Platform.Windows.PowerBIDesktop;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bravo.Desktop.PowerBIDesktop;

internal static class PowerBIDesktopServiceCollectionExtensions
{
    /// <summary>
    /// Adds the Power BI Desktop report source, and the launcher that opens a Power BI Desktop file and waits for its
    /// report.
    /// </summary>
    public static IServiceCollection AddPowerBIDesktop(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IPowerBIDesktopReportSource, PowerBIDesktopReportSource>();
        services.AddSingleton<IPowerBIDesktopLauncher, PowerBIDesktopLauncher>();

        return services;
    }
}
