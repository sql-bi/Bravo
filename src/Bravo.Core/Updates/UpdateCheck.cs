using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Policies;

namespace Bravo.Core.Updates;

/// <summary>
/// Checks the update feed for a release newer than the running build, and selects the release file that matches
/// the running copy of the application.
/// </summary>
public sealed class UpdateCheck(
    IReleaseFeed feed,
    IInstallationReader installationReader,
    ISystemBeep beep,
    UpdateCheckOptions options,
    ApplicationPolicies policies)
{
    private readonly IReleaseFeed _feed = feed;
    private readonly IInstallationReader _installationReader = installationReader;
    private readonly ISystemBeep _beep = beep;
    private readonly UpdateCheckOptions _options = options;
    private readonly ApplicationPolicies _policies = policies;

    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.UpdateCheckDisabled"/> when the <c>UpdateCheckEnabled</c> policy disables the check:
    /// no request is sent. <see cref="ErrorCode.UpdateCheckFailed"/> when the build has no update feed, or the
    /// feed cannot be downloaded or is not a valid update feed. One of the error codes of
    /// <see cref="Network.NetworkFailure"/> when the request did not reach the server and the cause is known.
    /// </exception>
    public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken)
    {
        // The UpdateCheckEnabled user setting is deliberately not checked here: it only controls whether the web UI
        // checks at startup, and the user can still check from the options dialog. The policy, when it is off,
        // blocks every check, so that the host sends no request to the update feed.
        if (_policies.UpdateCheckEnabled == false)
        {
            throw new BravoException(ErrorCode.UpdateCheckDisabled, "A policy of the administrator turned the update check off.");
        }

        if (_options.FeedAddress is not { } feedAddress)
        {
            throw new BravoException(ErrorCode.UpdateCheckFailed, "This build reads no update feed.");
        }

        var release = await _feed.ReadAsync(feedAddress, cancellationToken).ConfigureAwait(false);

        var installation = _installationReader.Read();
        var downloadAddress = UpdateFile.GetAddress(release.Download, installation, _options.IncludesRuntime);

        // All four parts of the two versions are compared. A preview build of a version, such as 1.1.0.187, is
        // therefore older than the release of that version, 1.1.0.188, and is offered the release.
        var isNewer = release.Version > _options.FileVersion;
        if (isNewer)
        {
            // As in 1.0.x, every check that finds a newer release plays the system sound: the check when the web
            // UI starts and each check from the options dialog.
            _beep.Play();
        }

        return new UpdateCheckResult(release.Version, isNewer, downloadAddress, release.ReleaseNotes);
    }
}
