using Bravo.Api;
using Bravo.Desktop.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Desktop.Development;

internal static class DevelopmentServiceCollectionExtensions
{
    /// <summary>
    /// Registers what the <c>--dev-*</c> options ask of the host: the additional allowed origin of the API,
    /// <see cref="ConnectionFileWriter"/> and <see cref="DevelopmentCrashTrigger"/>.
    /// </summary>
    /// <remarks>
    /// With <see cref="DevelopmentOptions.None"/>, as in every release build, it registers nothing.
    /// </remarks>
    public static IServiceCollection AddDevelopmentOptions(this IServiceCollection services, DevelopmentOptions options)
    {
        if (options.AllowedOrigin is { } origin)
        {
            services.Configure<ApiOptions>(api => api.AllowedOrigins.Add(origin));
        }

        if (options.ConnectionFilePath is not null)
        {
            services.AddSingleton(options);
            services.AddHostedService<ConnectionFileWriter>();
        }

        if (options.Crash is { } crash)
        {
            services.AddHostedService(
                provider => new DevelopmentCrashTrigger(crash, provider.GetRequiredService<MainWindowDispatcher>()));
        }

        return services;
    }
}
