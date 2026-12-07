using System;
using System.Globalization;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Hosting;
using Bravo.Core.Network;
using Bravo.Core.Policies;

namespace Bravo.Core.Updates;

/// <summary>
/// Checks the update feed for a release that is newer than the running application.
/// </summary>
/// <remarks>
/// The host creates the <see cref="HttpClient"/> with <c>IHttpClientFactory</c>, so the request goes through the
/// proxy that the user settings specify, and a request that doesn't reach the server fails with a network error
/// code.
/// </remarks>
public sealed class UpdateCheckService(
    HttpClient httpClient,
    UpdateCheckOptions options,
    BravoHostEnvironment environment,
    ApplicationPolicies policies,
    IInstallationReader installationReader,
    ISystemBeep systemBeep,
    TimeProvider timeProvider)
{
    private readonly HttpClient _httpClient = httpClient;
    private readonly Uri? _feedAddress = options.FeedAddress;
    private readonly BravoHostEnvironment _environment = environment;
    private readonly ApplicationPolicies _policies = policies;
    private readonly IInstallationReader _installationReader = installationReader;
    private readonly ISystemBeep _systemBeep = systemBeep;
    private readonly TimeProvider _timeProvider = timeProvider;

    /// <summary>
    /// Reads the release from the update feed and compares its version with the running application. If the
    /// release is newer, plays the system sound.
    /// </summary>
    /// <exception cref="BravoException">
    /// The check failed. The error code is <see cref="ErrorCode.UpdateCheckDisabled"/> if a policy disables the
    /// update check, in which case no request is sent; <see cref="ErrorCode.UpdateCheckFailed"/> if the
    /// application has no update feed, or the feed can't be downloaded or isn't valid; or a network error code
    /// if the request didn't reach the server.
    /// </exception>
    public async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        // The UpdateCheckEnabled user setting is deliberately ignored. It only determines whether the web UI
        // checks at startup, and the user can still check from the options dialog. The policy blocks every
        // check, so that the application never contacts the update feed.
        if (_policies.UpdateCheckEnabled == false)
        {
            throw new BravoException(ErrorCode.UpdateCheckDisabled, "A policy disables the update check.");
        }

        if (_feedAddress is null)
        {
            throw new BravoException(ErrorCode.UpdateCheckFailed, "The application has no update feed.");
        }

        var json = await GetFeedAsync(_feedAddress, cancellationToken).ConfigureAwait(false);
        if (!ProductRelease.TryParse(json, out var release))
        {
            throw new BravoException(ErrorCode.UpdateCheckFailed, "The update feed isn't valid.");
        }

        var downloadAddress = release.GetFileAddress(_installationReader.ReadContext(), _environment.IsSelfContained);

        // All four components are compared, so a preview build of a version, such as 1.1.0.187, is older than
        // the release of that version, 1.1.0.188.
        var isNewer = release.Version > _environment.FileVersion;
        if (isNewer)
        {
            _systemBeep.Play();
        }

        return new UpdateCheckResult
        {
            Version = release.Version,
            IsNewer = isNewer,
            DownloadAddress = downloadAddress,
            ReleaseNotesAddress = release.ReleaseNotesAddress,
        };
    }

    private async Task<string> GetFeedAsync(Uri feedAddress, CancellationToken cancellationToken)
    {
        // The nocache parameter changes every second, so that a cache between the application and the storage
        // account can't return a feed that a release has since replaced. A query in the feed address is kept.
        var seconds = _timeProvider.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var query = feedAddress.Query.Length > 1 ? $"{feedAddress.Query[1..]}&" : string.Empty;
        var requestUri = new UriBuilder(feedAddress) { Query = $"{query}nocache={seconds}" }.Uri;
        try
        {
            // GetStringAsync decodes the content with the charset of the Content-Type header. If the header has
            // no charset, it uses the encoding of the byte order mark, or UTF-8 if there's none.
            return await _httpClient.GetStringAsync(requestUri, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            // The response status isn't a success code, or the request failed for a cause that the message
            // handler doesn't convert into a network error code.
            throw new BravoException(ErrorCode.UpdateCheckFailed, "The update feed couldn't be downloaded.", exception);
        }
        catch (InvalidOperationException exception)
        {
            // The charset of the Content-Type header isn't a known encoding.
            throw new BravoException(ErrorCode.UpdateCheckFailed, "The update feed couldn't be read.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The caller didn't cancel the request, so HttpClient.Timeout elapsed.
            throw NetworkFailure.CreateTimeout(feedAddress, exception);
        }
    }
}
