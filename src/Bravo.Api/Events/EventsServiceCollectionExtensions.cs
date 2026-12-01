using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bravo.Api.Events;

internal static class EventsServiceCollectionExtensions
{
    public static IServiceCollection AddApiEvents(this IServiceCollection services)
    {
        services.TryAddSingleton(new EventLogOptions());
        services.AddSingleton<EventLog>();
        services.AddSingleton<IHostEventPublisher, HostEventPublisher>();

        return services;
    }
}
