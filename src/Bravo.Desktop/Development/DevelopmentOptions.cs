using System;

namespace Bravo.Desktop.Development;

/// <summary>
/// The values of the <c>--dev-*</c> command-line options, which only a development build accepts
/// (<c>ActivationCommandLine.Parse</c>).
/// </summary>
/// <remarks>
/// They let the web UI run in a browser, and let a test use an update feed, a data folder, a policy key and a
/// telemetry endpoint of its own, or cause a crash.
/// </remarks>
internal sealed record DevelopmentOptions
{
    /// <summary>
    /// No development option: the value in every release build.
    /// </summary>
    public static DevelopmentOptions None { get; } = new();

    /// <summary>
    /// From <c>--dev-origin</c>: one more origin that the CORS policy of the API allows.
    /// </summary>
    /// <remarks>
    /// It is the origin of the development server, such as <c>http://127.0.0.1:8098</c>.
    /// </remarks>
    public string? AllowedOrigin { get; init; }

    /// <summary>
    /// From <c>--dev-connection-file</c>: the file to which <see cref="ConnectionFileWriter"/> writes the API
    /// address and token.
    /// </summary>
    /// <remarks>
    /// Any process that can read the file can call the API of this development build.
    /// </remarks>
    public string? ConnectionFilePath { get; init; }

    /// <summary>
    /// The URL of the update feed, from <c>--dev-update-feed</c>.
    /// </summary>
    /// <remarks>
    /// A development build has no other update feed: without this option its update check fails.
    /// </remarks>
    public Uri? UpdateFeedAddress { get; init; }

    /// <summary>
    /// From <c>--dev-data-folder</c>: the data folder, instead of <c>%LOCALAPPDATA%\Bravo.Development</c>.
    /// </summary>
    /// <remarks>
    /// A test passes a temporary folder, so it has a settings file and a WebView2 user data folder of its own.
    /// </remarks>
    public string? DataFolderPath { get; init; }

    /// <summary>
    /// From <c>--dev-policy-key</c>: the registry key under <c>HKEY_CURRENT_USER</c> from which the build reads
    /// its policies.
    /// </summary>
    /// <remarks>
    /// Without it a development build reads no policy, so the policies configured on the computer do not change the
    /// result of a test.
    /// </remarks>
    public string? PolicyKeyName { get; init; }

    /// <summary>
    /// The origin of the telemetry ingestion endpoint of the build, such as a test endpoint on the loopback
    /// address.
    /// </summary>
    /// <remarks>
    /// Without it, a development build sends no telemetry.
    /// </remarks>
    public string? TelemetryEndpoint { get; init; }

    /// <summary>
    /// From <c>--dev-crash</c>: where the build throws an unhandled exception, or <see langword="null"/> for no
    /// crash.
    /// </summary>
    public DevelopmentCrash? Crash { get; init; }
}
