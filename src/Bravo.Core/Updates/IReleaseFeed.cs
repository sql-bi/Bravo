using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.Updates;

public interface IReleaseFeed
{
    /// <summary>
    /// Downloads the update feed at <paramref name="address"/> and returns the release that it describes.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.UpdateCheckFailed"/> when the feed cannot be downloaded or is not a valid update
    /// feed. One of the error codes of <see cref="Network.NetworkFailure"/> when the request did not reach the
    /// server and the cause is known.
    /// </exception>
    Task<PublishedRelease> ReadAsync(Uri address, CancellationToken cancellationToken);
}
