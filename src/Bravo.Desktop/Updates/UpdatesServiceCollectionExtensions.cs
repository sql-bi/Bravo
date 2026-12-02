using System;
using Bravo.Core.Updates;
using Bravo.Platform.Windows.Updates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bravo.Desktop.Updates;

internal static class UpdatesServiceCollectionExtensions
{
    // Every installed copy, of 1.0.x and of this version, has this URL compiled in: it cannot change. The feed is
    // not replaced with the GitHub REST API, which limits unauthenticated requests to 60 per hour for each IP
    // address: all the users behind one proxy server share that limit.
    // https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api
    private static readonly Uri s_releaseFeedAddress =
        new("https://bravorelease.blob.core.windows.net/bravo-public/currentversion.json");

    /// <summary>
    /// Registers the update check.
    /// </summary>
    /// <remarks>
    /// A release build reads the update feed of the releases. A development build reads only
    /// <paramref name="developmentFeedAddress"/>, the URL that <c>--dev-update-feed</c> names on its command line:
    /// without it the build has no update feed, and every check fails with <c>UpdateCheckFailed</c>.
    /// </remarks>
    public static IServiceCollection AddUpdates(
        this IServiceCollection services,
        BuildIdentity identity,
        Uri? developmentFeedAddress)
    {
        var options = new UpdateCheckOptions
        {
            FeedAddress = identity.IsDevelopmentBuild ? developmentFeedAddress : s_releaseFeedAddress,
            FileVersion = identity.FileVersion,
            IncludesRuntime = identity.IncludesRuntime,
        };

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(options);
        services.AddHttpClient<IReleaseFeed, HttpReleaseFeed>();
        services.AddSingleton<ISystemBeep, SystemBeep>();
        services.AddTransient<UpdateCheck>();

        return services;
    }
}
