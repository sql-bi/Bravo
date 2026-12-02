using System;
using Bravo.Core.Policies;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Desktop.Policies;

internal static class PoliciesServiceCollectionExtensions
{
    /// <summary>
    /// Registers the policies as a singleton.
    /// </summary>
    /// <remarks>
    /// They were read before the host was built and do not change while the application runs.
    /// </remarks>
    public static IServiceCollection AddPolicies(this IServiceCollection services, ApplicationPolicies policies)
    {
        ArgumentNullException.ThrowIfNull(policies);

        services.AddSingleton(policies);

        return services;
    }
}
