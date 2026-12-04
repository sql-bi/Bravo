using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Broker;

namespace Bravo.Platform.Windows.PowerBI.Service.Entra;

/// <summary>
/// Creates the sign-in library's client for an environment and a sign-in method.
/// </summary>
internal sealed class MsalClientFactory(MsalHttpClientFactory httpClientFactory, MsalTokenCache tokenCache, EntraClientOptions options)
{
    // The redirect URI for a system browser sign-in, where the library listens on a port that it picks:
    // https://learn.microsoft.com/entra/msal/dotnet/acquiring-tokens/using-web-browsers#how-to-use-the-default-system-browser
    // A broker client sets it too. The library falls back to the browser on a Windows version without a broker,
    // and derives the broker's own redirect URI from the client ID.
    private const string LoopbackRedirectUri = "http://localhost";

    private readonly MsalHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly MsalTokenCache _tokenCache = tokenCache;
    private readonly EntraClientOptions _options = options;

    /// <summary>
    /// Creates a client for <paramref name="method"/>.
    /// </summary>
    /// <remarks>
    /// Using the Windows broker is a property of the client, so each method needs its own client. All clients
    /// share the same token cache.
    /// </remarks>
    public async Task<IPublicClientApplication> CreateAsync(ServiceEnvironment environment, SignInMethod method)
    {
        var builder = PublicClientApplicationBuilder.Create(environment.ClientId)
            .WithAuthority(environment.Authority.AbsoluteUri)
            .WithRedirectUri(LoopbackRedirectUri)
            .WithHttpClientFactory(_httpClientFactory);

        if (method == SignInMethod.Broker)
        {
            var broker = new BrokerOptions(BrokerOptions.OperatingSystems.Windows) { Title = _options.BrokerTitle };
            builder = builder.WithBroker(broker);
        }

        var client = builder.Build();
        await _tokenCache.RegisterAsync(client.UserTokenCache).ConfigureAwait(false);

        return client;
    }
}
