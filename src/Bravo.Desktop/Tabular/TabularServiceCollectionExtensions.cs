using Bravo.Core.Tabular;
using Bravo.Platform.Windows.Tabular;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Desktop.Tabular;

internal static class TabularServiceCollectionExtensions
{
    /// <summary>
    /// Adds the factory that opens connections to the Analysis Services instances that hold models, and the servers
    /// that activations specified.
    /// </summary>
    public static IServiceCollection AddTabularConnections(this IServiceCollection services)
    {
        services.AddSingleton<ActivatedServers>();

        // The connection factory keeps the semantic model source, a typed client, for the life of the application, which
        // is safe because IHttpClientFactory never replaces the handler (see AddNetwork).
        services.AddSingleton<ITabularConnectionFactory, TabularConnectionFactory>();

        return services;
    }
}
