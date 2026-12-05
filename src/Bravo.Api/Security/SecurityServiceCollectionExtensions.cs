using System;
using System.Linq;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Bravo.Api.Security;

internal static class SecurityServiceCollectionExtensions
{
    /// <summary>
    /// The only host name that host filtering accepts in the <c>Host</c> header, which is the loopback address
    /// that Kestrel listens on.
    /// </summary>
    /// <remarks>
    /// A request with any other host name is rejected with status 400. This check prevents DNS rebinding
    /// attacks, in which a web page calls the API through a domain name that resolves to <c>127.0.0.1</c>.
    /// </remarks>
    public const string AllowedHost = "127.0.0.1";

    // Every request from the web UI is cross-origin and has an Authorization header, so it requires a preflight
    // request. Without Access-Control-Max-Age, browsers cache a preflight response for 5 seconds. Chromium caps
    // the value at 2 hours.
    // https://developer.mozilla.org/docs/Web/HTTP/Reference/Headers/Access-Control-Max-Age
    private static readonly TimeSpan s_preflightMaxAge = TimeSpan.FromHours(2);

    /// <summary>
    /// Adds the services that protect the API, which any program or web page on the computer can connect to.
    /// These are bearer token authentication, host filtering, and the CORS policy.
    /// </summary>
    public static IServiceCollection AddApiSecurity(this IServiceCollection services)
    {
        services.AddSingleton<ApiToken>();

        // Don't call AddAuthentication. It also calls AddDataProtection, which loads the key ring when the host
        // starts. Loading the key ring reads a key directory in the user profile and creates a key there, and
        // the token handler doesn't protect any data. Register only what AddAuthentication adds for a handler.
        // https://github.com/dotnet/aspnetcore/issues/47410
        services.AddAuthenticationCore();
        services.AddWebEncoders();
        services.TryAddSingleton(TimeProvider.System);
        new AuthenticationBuilder(services).AddScheme<AuthenticationSchemeOptions, ApiTokenAuthenticationHandler>(
            ApiTokenAuthenticationDefaults.AuthenticationScheme,
            configureOptions: null);

        // The fallback policy applies to every endpoint without authorization metadata and to requests that
        // match no endpoint. As a result, new routes require the token without any extra code, and a request
        // without the token gets a 401 for any path.
        // https://learn.microsoft.com/aspnet/core/security/authorization/policies#default-and-fallback-policies
        var requireToken = new AuthorizationPolicyBuilder(ApiTokenAuthenticationDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .Build();
        services.AddAuthorizationBuilder().SetFallbackPolicy(requireToken);

        services.AddHostFiltering(options =>
        {
            options.AllowedHosts = [AllowedHost];
            options.AllowEmptyHosts = false;

            // Suppress the default message from the middleware so that the 400 response has no body.
            // UseStatusCodePages then writes a problem details response.
            options.IncludeFailureMessage = false;
        });

        services.AddCors();
        services.AddOptions<CorsOptions>().Configure<IOptions<ApiOptions>>(AddDefaultPolicy);

        return services;
    }

    private static void AddDefaultPolicy(CorsOptions cors, IOptions<ApiOptions> api)
    {
        // Don't use wildcards or AllowCredentials. The web UI sets the Authorization header itself, and the API
        // doesn't use cookies.
        var origins = api.Value.AllowedOrigins.ToArray();
        cors.AddDefaultPolicy(policy => policy
            .WithOrigins(origins)
            .WithMethods(HttpMethods.Get, HttpMethods.Post, HttpMethods.Put, HttpMethods.Delete)
            .WithHeaders(HeaderNames.Authorization, HeaderNames.ContentType)
            .SetPreflightMaxAge(s_preflightMaxAge));
    }
}
