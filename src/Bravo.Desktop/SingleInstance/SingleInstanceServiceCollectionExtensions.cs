using System;
using Bravo.Platform.Windows.SingleInstance;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bravo.Desktop.SingleInstance;

internal static class SingleInstanceServiceCollectionExtensions
{
    /// <summary>
    /// Registers the hand-over listener of the single-instance owner.
    /// </summary>
    /// <remarks>
    /// <paramref name="ownership"/> was acquired before the host was built. It is registered as an instance, which
    /// the container does not dispose: <c>Program.Main</c> disposes it after the host, on the thread that acquired
    /// it.
    /// </remarks>
    public static IServiceCollection AddSingleInstance(
        this IServiceCollection services,
        InstanceOwnership ownership,
        SingleInstanceOptions options)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(ownership);
        services.AddSingleton(options);
        services.AddSingleton<IHandOverReceiver, ActivationHandOverReceiver>();
        services.AddSingleton<HandOverListener>();
        services.AddHostedService<HandOverListenerService>();

        return services;
    }
}
