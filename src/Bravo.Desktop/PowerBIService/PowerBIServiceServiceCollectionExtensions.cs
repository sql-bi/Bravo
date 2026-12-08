using System;
using System.Net.Http;
using Bravo.Core.Browser;
using Bravo.Core.Hosting;
using Bravo.Core.PowerBIService;
using Bravo.Platform.Windows.PowerBIService;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Bravo.Desktop.PowerBIService;

internal static class PowerBIServiceServiceCollectionExtensions
{
    /// <summary>
    /// Adds the Power BI sign-in manager, the clients of the Power BI service and of Microsoft Entra ID, and the
    /// semantic model source. The sign-in manager holds the profile of the signed-in account.
    /// </summary>
    /// <remarks>
    /// The token cache is a file in the data directory, which the first sign-in creates.
    /// </remarks>
    public static IServiceCollection AddPowerBIService(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<PowerBISignInManager>();

        // The sign-in manager is a singleton, and so are the clients that it uses. Each one keeps its HttpClient from
        // IHttpClientFactory for the life of the application, which is safe because the factory never replaces the
        // handler, whose pooled connections end after two minutes (see AddNetwork).
        services.AddSingleton<IPowerBIGlobalServiceClient>(
            provider => new PowerBIGlobalServiceClient(CreateHttpClient(provider, nameof(PowerBIGlobalServiceClient))));
        services.AddSingleton<IEntraSignInClient>(provider => new MsalSignInClient(
            CreateHttpClient(provider, nameof(MsalSignInClient)),
            provider.GetRequiredService<IBrowserLauncher>(),
            provider.GetRequiredService<MainFormDispatcher>().GetWindowHandleAsync,
            provider.GetRequiredService<BravoHostEnvironment>(),
            provider.GetRequiredService<ILogger<MsalSignInClient>>()));
        services.AddHttpClient<ISemanticModelSource, SemanticModelSource>();

        return services;
    }

    private static HttpClient CreateHttpClient(IServiceProvider provider, string name)
    {
        return provider.GetRequiredService<IHttpClientFactory>().CreateClient(name);
    }
}
