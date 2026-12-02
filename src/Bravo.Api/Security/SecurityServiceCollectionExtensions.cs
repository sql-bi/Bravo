using System;
using System.Linq;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Bravo.Api.Security;

internal static class SecurityServiceCollectionExtensions
{
    /// <summary>
    /// The only host name that host filtering accepts in the <c>Host</c> header of a request: the loopback address
    /// that Kestrel listens on.
    /// </summary>
    /// <remarks>
    /// A request with any other host name gets status 400. The check stops a DNS rebinding attack, in which a web
    /// page calls the API through a domain name that resolves to <c>127.0.0.1</c>.
    /// </remarks>
    public const string AllowedHost = "127.0.0.1";

    // Every request of the web UI needs a preflight request, because it is cross-origin and has the Authorization
    // header. Without the Access-Control-Max-Age header a browser caches a preflight response for 5 seconds. 2 hours
    // is the longest time that Chromium, on which WebView2 is based, caches one.
    // https://developer.mozilla.org/docs/Web/HTTP/Reference/Headers/Access-Control-Max-Age
    /// <summary>
    /// The <c>Access-Control-Max-Age</c> of a CORS preflight response.
    /// </summary>
    private static readonly TimeSpan s_preflightMaxAge = TimeSpan.FromHours(2);

    /// <summary>
    /// Registers the protections of the API, which any program and any web page on this computer can connect to:
    /// bearer token authentication, host filtering and the CORS policy.
    /// </summary>
    public static IServiceCollection AddApiSecurity(this IServiceCollection services)
    {
        services.AddSingleton<ApiToken>();
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, ApiTokenAuthenticationHandler>(
            ApiTokenAuthenticationDefaults.AuthenticationScheme,
            configureOptions: null);

        // The fallback authorization policy applies to every endpoint without authorization metadata and to a
        // request that matches no endpoint. A route added later therefore requires the token with no code of its
        // own, and a request without the token gets status 401 for any path.
        // https://learn.microsoft.com/aspnet/core/security/authorization/policies#default-and-fallback-policies
        var tokenRequired = new AuthorizationPolicyBuilder(ApiTokenAuthenticationDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .Build();
        services.AddAuthorizationBuilder().SetFallbackPolicy(tokenRequired);

        services.AddHostFiltering(options =>
        {
            options.AllowedHosts = [AllowedHost];
            options.AllowEmptyHosts = false;

            // Without the default message of the host filtering middleware, its 400 response has no body, and
            // UseStatusCodePages writes a problem details response like the one of every other error.
            options.IncludeFailureMessage = false;
        });

        services.AddCors();
        services.AddOptions<CorsOptions>().Configure<IOptions<ApiOptions>>(AddDefaultPolicy);

        return services;
    }

    private static void AddDefaultPolicy(CorsOptions cors, IOptions<ApiOptions> api)
    {
        // The CORS policy lists the origins, the methods and the request headers explicitly, with no wildcard. It
        // does not call AllowCredentials: the web UI sets the Authorization header in its own code, and the API
        // uses no cookie that a browser would send by itself.
        var origins = api.Value.AllowedOrigins.ToArray();
        cors.AddDefaultPolicy(policy => policy
            .WithOrigins(origins)
            .WithMethods(HttpMethods.Get, HttpMethods.Post, HttpMethods.Put, HttpMethods.Delete)
            .WithHeaders(HeaderNames.Authorization, HeaderNames.ContentType)
            .SetPreflightMaxAge(s_preflightMaxAge));
    }
}
