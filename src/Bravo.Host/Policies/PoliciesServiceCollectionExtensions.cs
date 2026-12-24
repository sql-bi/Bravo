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
        // Reading the value of a failed result throws, so no code can go on as if no policy were set.
        services.AddSingleton(provider => provider.GetRequiredService<Result<ApplicationPolicies>>().Value);

        return services;
    }
}
