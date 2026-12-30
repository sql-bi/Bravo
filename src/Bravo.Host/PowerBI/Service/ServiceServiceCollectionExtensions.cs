using System;
using System.Threading;
using Bravo.Core.PowerBI.Service;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.PowerBI.Service;

internal static class ServiceServiceCollectionExtensions
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Adds <see cref="ServiceSignInManager"/>. The program that runs the host must add an
    /// <see cref="IServiceAccountProtector"/> and an <see cref="IServiceAuthenticator"/>.
    /// </summary>
    public static IServiceCollection AddPowerBIService(this IServiceCollection services)
    {
        // The singleton below keeps the client, so the factory can never replace its handler. With a lifetime, it would
        // go on checking whether it can.
        services.AddHttpClient<ServiceClient>(client => client.Timeout = s_timeout)
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan);
        services.AddSingleton<ServiceAccountFile>();
        services.AddSingleton<ServiceSignInManager>();

        return services;
    }
}
