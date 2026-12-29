using Bravo.Core.Features.ManageDates;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Features.ManageDates;

internal static class ManageDatesServiceCollectionExtensions
{
    public static IServiceCollection AddManageDates(this IServiceCollection services)
    {
        services.AddSingleton<DateTemplates>();

        return services;
    }
}
