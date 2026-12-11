using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;

namespace Bravo.Host.Authentication;

internal static class ApiTokenAuthenticationExtensions
{
    /// <summary>
    /// Registers the API token scheme with a random token that lives only in memory, so every run gets a new one.
    /// </summary>
    public static AuthenticationBuilder AddApiToken(this AuthenticationBuilder builder)
    {
        var token = RandomNumberGenerator.GetHexString(64, lowercase: true);

        return builder.AddScheme<ApiTokenAuthenticationOptions, ApiTokenAuthenticationHandler>(
            ApiTokenAuthenticationDefaults.AuthenticationScheme,
            options => options.Token = token);
    }
}
