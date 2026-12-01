using Bravo.Core.Reports;
using Bravo.Platform.Windows.Reports;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Desktop.Reports;

internal static class ReportsServiceCollectionExtensions
{
    public static IServiceCollection AddReports(this IServiceCollection services)
    {
        services.AddSingleton<ILocalReportSource, PowerBIDesktopReportSource>();

        return services;
    }
}
