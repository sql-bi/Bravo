using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Authentication;

internal static class AuthenticationServiceCollectionExtensions
{
    public static IServiceCollection AddApiKeyAuthentication(this IServiceCollection services)
    {
        // AddAuthentication would also register Data Protection, which reads its key ring from the user's profile
        // every time the host starts and creates one the first time. This scheme only needs the core services, and the
        // UrlEncoder that AuthenticationHandler asks for.
        services.AddWebEncoders();
        services.AddAuthenticationCore(options =>
        {
            options.AddScheme<ApiKeyAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, displayName: null);
            options.DefaultScheme = ApiKeyAuthenticationHandler.SchemeName;
        });

        return services;
    }
}
