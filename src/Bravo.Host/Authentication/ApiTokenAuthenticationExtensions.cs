using Microsoft.AspNetCore.Authentication;

namespace Bravo.Host.Authentication;

internal static class ApiTokenAuthenticationExtensions
{
    public static AuthenticationBuilder AddApiToken(this AuthenticationBuilder builder)
    {
        return builder.AddScheme<ApiTokenAuthenticationOptions, ApiTokenAuthenticationHandler>(
            ApiTokenAuthenticationDefaults.AuthenticationScheme, configureOptions: null);
    }
}
