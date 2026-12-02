using System;
using System.Globalization;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Network;
using Bravo.Core.Updates;

namespace Bravo.Platform.Windows.Updates;

/// <summary>
/// Downloads the update feed over HTTP.
/// </summary>
/// <remarks>
/// The host creates its <see cref="HttpClient"/> with <c>IHttpClientFactory</c>: the client uses the proxy from
/// the settings, and a request that does not reach the server fails with an error code of
/// <see cref="NetworkFailure"/>.
/// </remarks>
public sealed class HttpReleaseFeed(HttpClient httpClient, TimeProvider timeProvider) : IReleaseFeed
{
    private readonly HttpClient _httpClient = httpClient;
    private readonly TimeProvider _timeProvider = timeProvider;

    public async Task<PublishedRelease> ReadAsync(Uri address, CancellationToken cancellationToken)
    {
        string text;
        try
        {
            // The feed is read as text, never parsed from its bytes as UTF-8. GetStringAsync decodes the body
            // with the charset of the Content-Type header; when the header has none, with the encoding of the
            // byte order mark; otherwise as UTF-8. The feed that the 1.0.x releases published is UTF-16 with a
            // byte order mark and no charset. A release of this version writes UTF-8 without a byte order mark.
            text = await _httpClient.GetStringAsync(AddCacheBuster(address), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException)
        {
            // HttpRequestException: the status code of the response is not a success, or the request failed for
            // a cause that NetworkFailure does not identify. InvalidOperationException: the charset of the
            // Content-Type header is not a known encoding.
            throw new BravoException(ErrorCode.UpdateCheckFailed, "The update feed cannot be read.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The caller did not cancel: HttpClient.Timeout elapsed. The client keeps the default timeout of
            // 100 seconds, as in 1.0.x.
            throw NetworkFailure.TimedOut(address, exception);
        }

        return ReleaseFeedDocument.Parse(text);
    }

    private Uri AddCacheBuster(Uri address)
    {
        // The query string changes every second, so that a cache between the application and the storage account
        // does not return a feed that a release has since replaced. 1.0.x sends the same "nocache" parameter.
        var seconds = _timeProvider.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

        return new UriBuilder(address) { Query = $"nocache={seconds}" }.Uri;
    }
}
