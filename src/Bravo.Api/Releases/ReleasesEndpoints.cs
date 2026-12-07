using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Updates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Api.Releases;

internal static class ReleasesEndpoints
{
    public static void MapReleases(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/releases/latest", GetLatestReleaseAsync)
            .WithName("GetLatestRelease")
            .WithTags("Releases")
            .WithSummary(
                "Reads the latest release from the update feed and returns whether it's newer than the running "
                + "application, with the URL of the release file for this copy. If the release is newer, the host "
                + "also plays the Windows Default Beep sound. If a policy disables the update check, the host doesn't "
                + "contact the update feed and returns the UpdateCheckDisabled error.")
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Ok<LatestRelease>> GetLatestReleaseAsync(
        UpdateCheckService updateCheckService,
        CancellationToken cancellationToken)
    {
        var result = await updateCheckService.CheckForUpdateAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.Ok(LatestRelease.FromResult(result));
    }
}
