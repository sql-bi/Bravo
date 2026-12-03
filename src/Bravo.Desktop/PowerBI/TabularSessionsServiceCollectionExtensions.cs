using Bravo.Core.PowerBI.Tabular;
using Bravo.Platform.Windows.PowerBI.Tabular;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Desktop.PowerBI;

internal static class TabularSessionsServiceCollectionExtensions
{
    public static IServiceCollection AddTabularSessions(this IServiceCollection services)
    {
        services.AddSingleton<ITabularSessionFactory, TabularSessionFactory>();

        return services;
    }
}
