using System;
using Bravo.Core.Updates;
using Bravo.Platform.Windows.Updates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Bravo.Desktop.Updates;

internal static class UpdatesServiceCollectionExtensions
{
    /// <summary>
    /// Adds the update check, which reads the update feed in <see cref="UpdateCheckOptions"/> with a client from
    /// <see cref="System.Net.Http.IHttpClientFactory"/>.
    /// </summary>
    public static IServiceCollection AddUpdates(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<UpdateCheckOptions>();
        services.AddSingleton<ISystemBeep, SystemBeep>();
        services.AddHttpClient(nameof(UpdateCheckService)).AddTypedClient((httpClient, provider) =>
            ActivatorUtilities.CreateInstance<UpdateCheckService>(
                provider,
                httpClient,
                provider.GetRequiredService<IOptions<UpdateCheckOptions>>().Value));

        return services;
    }
}
