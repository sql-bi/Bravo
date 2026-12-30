using System;
using System.Threading;
using Bravo.Core.PowerBI.Service;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace Bravo.Host.PowerBI.Service;

internal static class ServiceServiceCollectionExtensions
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Adds <see cref="ServiceSignInManager"/> and <see cref="ServiceSemanticModelProvider"/>. The program that runs
    /// the host must add an <see cref="IServiceAccountProtector"/>, an <see cref="IServiceAuthenticator"/> and an
    /// <see cref="IServiceEngineClient"/>.
    /// </summary>
    public static IServiceCollection AddPowerBIService(this IServiceCollection services)
    {
        // The singleton below keeps the client, so the factory can never replace its handler. With a lifetime, it would
        // go on checking whether it can.
        services.AddHttpClient<ServiceClient>(client => client.Timeout = s_timeout)
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan)
            .AddResilienceHandler(
                "retry",
                (builder, context) => builder.AddRetry(context.GetOptions<HttpRetryStrategyOptions>()));
        services.Configure<HttpRetryStrategyOptions>(ConfigureRetry);
        services.AddSingleton<ServiceAccountFile>();
        services.AddSingleton<ServiceSemanticModelProvider>();
        services.AddSingleton<ServiceSignInManager>();

        return services;
    }

    /// <summary>
    /// Configures how the client retries a request after a transient failure, such as a lost connection or a busy
    /// server. The client's timeout covers all the attempts together.
    /// </summary>
    private static void ConfigureRetry(HttpRetryStrategyOptions options)
    {
        options.Delay = TimeSpan.FromSeconds(2);
        options.MaxRetryAttempts = 2;
        options.DisableForUnsafeHttpMethods();
    }
}
