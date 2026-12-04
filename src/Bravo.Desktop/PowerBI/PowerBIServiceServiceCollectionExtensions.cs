using System;
using System.Net.Http;
using Bravo.Core.Browser;
using Bravo.Core.PowerBI.Service;
using Bravo.Platform.Windows.PowerBI.Service;
using Bravo.Platform.Windows.PowerBI.Service.Entra;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Bravo.Desktop.PowerBI;

internal static class PowerBIServiceServiceCollectionExtensions
{
    // This version's token cache. It isn't the ".msalcache" file that 1.0.x keeps in the same folder: that file
    // has a different format, and a 1.0.x installation that runs later for the same user still reads it.
    private const string TokenCacheFileName = "entra-token-cache.bin";

    // The name of the HTTP client that the sign-in library uses.
    private const string EntraClientName = "Entra";

    /// <summary>
    /// Registers the Power BI sign-in, the signed-in account's session, and its semantic model list.
    /// </summary>
    /// <remarks>
    /// The sign-in token cache is a file in <paramref name="dataFolder"/>, created at the first sign-in.
    /// </remarks>
    public static IServiceCollection AddPowerBIService(this IServiceCollection services, DataFolder dataFolder)
    {
        ArgumentNullException.ThrowIfNull(dataFolder);

        var options = new EntraClientOptions
        {
            TokenCacheFolder = dataFolder.Path,
            TokenCacheFileName = TokenCacheFileName,
            BrokerTitle = Product.Name,
        };

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ServiceSessionStore>();
        services.AddSingleton<SignInMethodSelector>();
        services.AddSingleton<IParentWindowProvider, MainWindowHandleProvider>();
        services.AddSingleton<IEntraSignInClient>(provider => CreateSignInClient(provider, options));

        // IHttpClientFactory clients use the proxy settings and report the error code of a request that doesn't
        // reach its server. A singleton that receives one keeps it for the application's lifetime. That's safe:
        // the client's handler recycles its pooled connections every two minutes (ProxySelection.CreateHandler),
        // so DNS changes are picked up.
        services.AddHttpClient<IServiceDiscovery, HttpServiceDiscovery>();
        services.AddHttpClient<ISemanticModelSource, HttpSemanticModelSource>();
        services.AddHttpClient<IAccountPictureSource, HttpAccountPictureSource>();
        services.AddSingleton<SemanticModelCatalog>();

        services.AddTransient<ServiceSignIn>();
        services.AddTransient<ServiceSignOut>();
        services.AddTransient<AccountPicture>();

        return services;
    }

    private static MsalSignInClient CreateSignInClient(IServiceProvider provider, EntraClientOptions options)
    {
        var httpClient = provider.GetRequiredService<IHttpClientFactory>().CreateClient(EntraClientName);

        return new MsalSignInClient(
            httpClient,
            provider.GetRequiredService<IParentWindowProvider>(),
            provider.GetRequiredService<IBrowserLauncher>(),
            options,
            provider.GetRequiredService<ILoggerFactory>());
    }
}
