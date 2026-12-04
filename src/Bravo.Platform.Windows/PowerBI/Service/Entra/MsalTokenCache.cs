using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensions.Msal;

namespace Bravo.Platform.Windows.PowerBI.Service.Entra;

/// <summary>
/// Persists the sign-in library's token cache in a file that Windows encrypts for the user, so that an account
/// signs in silently the next time the application starts.
/// </summary>
/// <remarks>
/// This is the storage that Microsoft recommends for desktop applications
/// (<see href="https://learn.microsoft.com/entra/msal/dotnet/how-to/token-cache-serialization?tabs=desktop">token cache
/// serialization</see>). It isn't the <c>.msalcache</c> file of 1.0.x, which has a different format and which a
/// 1.0.x installation that runs later still reads.
/// </remarks>
internal sealed partial class MsalTokenCache
{
    private readonly EntraClientOptions _options;
    private readonly ILogger<MsalTokenCache> _logger;
    private readonly Lazy<Task<MsalCacheHelper?>> _helper;

    public MsalTokenCache(EntraClientOptions options, ILogger<MsalTokenCache> logger)
    {
        _options = options;
        _logger = logger;

        // Open the file at the first sign-in, not at startup: most runs never sign in.
        _helper = new Lazy<Task<MsalCacheHelper?>>(TryCreateHelperAsync);
    }

    /// <summary>
    /// Connects <paramref name="cache"/>, a client's token cache, to the file.
    /// </summary>
    /// <remarks>
    /// If the file can't be used, the client keeps its tokens in memory. Sign-in still works, but the user must
    /// sign in again the next time the application starts.
    /// </remarks>
    public async Task RegisterAsync(ITokenCache cache)
    {
        var helper = await _helper.Value.ConfigureAwait(false);

        helper?.RegisterCache(cache);
    }

    private async Task<MsalCacheHelper?> TryCreateHelperAsync()
    {
        try
        {
            var storage = new StorageCreationPropertiesBuilder(_options.TokenCacheFileName, _options.TokenCacheFolder).Build();
            var helper = await MsalCacheHelper.CreateAsync(storage).ConfigureAwait(false);

            // VerifyPersistence writes and reads a test value. A read-only folder, or a profile without Windows
            // data protection, fails here instead of at the end of a sign-in.
            helper.VerifyPersistence();

            return helper;
        }
        catch (MsalCachePersistenceException exception)
        {
            LogCacheNotPersisted(exception);

            return null;
        }
    }
}
