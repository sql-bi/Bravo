using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Authentication;

internal static class AuthenticationServiceCollectionExtensions
{
    public static IServiceCollection AddApiKeyAuthentication(this IServiceCollection services, string apiKey)
    {
        // AddAuthentication would also register Data Protection, which reads its key ring from the user's profile
        // every time the host starts and creates one the first time. This scheme only needs the core services.
        services.AddAuthenticationCore(authenticationOptions =>
        {
            authenticationOptions.AddScheme<ApiKeyAuthenticationHandler>("ApiKey", displayName: null);
        });
        // The authentication services ask the container for the handler before they create one themselves, and
        // only this registration can give it the key.
        services.AddTransient(_ => new ApiKeyAuthenticationHandler(apiKey));

        return services;
    }
}
