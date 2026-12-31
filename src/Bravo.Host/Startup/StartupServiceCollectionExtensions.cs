using Bravo.Core.Startup;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Startup;

internal static class StartupServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="StartupModelProvider"/> and its <see cref="StartupQueue"/>. The program that runs the host adds
    /// each start of Bravo to the queue.
    /// </summary>
    public static IServiceCollection AddStartup(this IServiceCollection services)
    {
        services.AddSingleton<StartupQueue>();
        services.AddSingleton<StartupModelProvider>();

        return services;
    }
}
