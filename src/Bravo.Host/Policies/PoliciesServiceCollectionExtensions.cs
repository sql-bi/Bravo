using System;
using Bravo.Core;
using Bravo.Core.Policies;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Policies;

internal static class PoliciesServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="ApplicationPolicies"/> for the code that follows them, and the result of reading them for the
    /// code that reports an error. The program that runs the host must add an <see cref="IPolicyReader"/>.
    /// </summary>
    public static IServiceCollection AddPolicies(this IServiceCollection services)
    {
        // The container keeps the result, even an error, so Bravo reads the policies only once.
        services.AddSingleton(provider => provider.GetRequiredService<IPolicyReader>().Read());
        services.AddSingleton(provider =>
        {
            var policies = provider.GetRequiredService<Result<ApplicationPolicies, PolicyException>>();

            // Don't let any code go on as if no policy were set.
            return policies.IsSuccess
                ? policies.Value
                : throw new InvalidOperationException("The group policies couldn't be read.", policies.Error);
        });

        return services;
    }
}
