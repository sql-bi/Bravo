using System;
using Bravo.Api.Events;
using Bravo.Api.Json;
using Bravo.Api.Problems;
using Bravo.Api.Security;
using Bravo.Api.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bravo.Api;

public static class ApiServiceCollectionExtensions
{
    /// <summary>
    /// Registers the services of the API.
    /// </summary>
    /// <remarks>
    /// It does not register Kestrel, which <see cref="LoopbackServerWebHostBuilderExtensions.UseLoopbackServer"/>
    /// adds, or the services that the route handlers take as parameters, such as <c>IUserSettingsStore</c>,
    /// <c>UpdateCheck</c> and <c>LogBuffer</c>: the hosting application registers those.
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

        // AddValidation must be called in this assembly: its source generator creates validation metadata only for
        // the types of the assembly that calls it.
        // https://learn.microsoft.com/aspnet/core/fundamentals/validation#register-validation-across-assemblies
        services.AddValidation();

        return services;
    }
}
