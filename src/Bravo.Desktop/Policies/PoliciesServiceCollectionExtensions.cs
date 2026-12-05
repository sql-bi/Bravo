using Bravo.Core.Policies;
using Bravo.Platform.Windows.Policies;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bravo.Desktop.Policies;

internal static class PoliciesServiceCollectionExtensions
{
    /// <summary>
    /// Adds the administrator policies, which are read from the registry keys in
    /// <see cref="RegistryPolicyReaderOptions"/>.
    /// </summary>
    /// <remarks>
    /// The policies are read when <see cref="ApplicationPolicies"/> is first resolved, and resolving it throws
    /// <see cref="PolicyReadException"/> if a key can't be read.
    /// </remarks>
    public static IServiceCollection AddPolicies(this IServiceCollection services)
    {
        services.AddOptions<RegistryPolicyReaderOptions>();
        services.AddSingleton(provider => RegistryPolicyReader.Read(
            provider.GetRequiredService<IOptions<RegistryPolicyReaderOptions>>().Value.Keys,
            provider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(RegistryPolicyReader).FullName!)));

        return services;
    }
}
