using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Api.Events;

internal static class EventsServiceCollectionExtensions
{
    public static IServiceCollection AddApiEvents(this IServiceCollection services)
    {
        services.AddOptions<HostEventBufferOptions>();
        services.AddSingleton<HostEventBuffer>();
        services.AddSingleton<IHostEventPublisher, HostEventPublisher>();

        return services;
    }
}
