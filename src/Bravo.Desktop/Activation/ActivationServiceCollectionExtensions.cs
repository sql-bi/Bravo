using Bravo.Core.Activation;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Desktop.Activation;

internal static class ActivationServiceCollectionExtensions
{
    // Requests wait in the channel only until the main window is shown and ActivationPump starts. 16 is more
    // than a user starts in that time. When the channel is full, a second process is answered Busy and retries.
    private const int Capacity = 16;

    public static IServiceCollection AddActivation(this IServiceCollection services)
    {
        services.AddSingleton<IActivationChannel>(_ => new ActivationChannel(Capacity));
        services.AddSingleton<ActivatedServers>();
        services.AddSingleton<ActivationPump>();

        return services;
    }
}
