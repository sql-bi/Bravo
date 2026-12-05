using System;
using Bravo.Api.Events;
using Bravo.Api.Json;
using Bravo.Api.Logging;
using Bravo.Api.Problems;
using Bravo.Api.Security;
using Bravo.Api.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bravo.Api;

public static class ApiServiceCollectionExtensions
{
    /// <summary>
    /// Adds the API services to the specified <see cref="IServiceCollection"/>.
    /// </summary>
    /// <remarks>
    /// The host is responsible for registering the server, by calling
    /// <see cref="LoopbackServerWebHostBuilderExtensions.UseLoopbackServer"/>, and the services that the route
    /// handlers take as parameters.
    /// </remarks>
    public static IServiceCollection AddApi(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<ApiOptions>();
        services.AddRoutingCore();
        services.AddSingleton<IApiAddressProvider, ServerAddressProvider>();

        services.AddApiJson();
        services.AddApiProblems();
        services.AddApiSecurity();
        services.AddApiEvents();
        services.AddApiLogging();

        // AddValidation must be called from this assembly. Its source generator produces validation code only
        // for types in the assembly that calls it.
        // https://learn.microsoft.com/aspnet/core/fundamentals/validation#register-validation-across-assemblies
        services.AddValidation();

        return services;
    }
}
