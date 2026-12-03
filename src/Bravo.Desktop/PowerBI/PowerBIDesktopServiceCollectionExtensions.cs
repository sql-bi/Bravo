using System;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bravo.Desktop.PowerBI;

internal static class PowerBIDesktopServiceCollectionExtensions
{
    /// <summary>
    /// Registers the list of the reports that are open in Power BI Desktop, and the opening of a Power BI Desktop
    /// file that waits for its report.
    /// </summary>
    public static IServiceCollection AddPowerBIDesktop(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IDesktopReportSource, DesktopReportSource>();
        services.AddSingleton<IDesktopFileLauncher, DesktopFileLauncher>();
        services.AddTransient<DesktopReportOpening>();

        return services;
    }
}
