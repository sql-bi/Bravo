using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text.Json;
using Bravo.Core.Browser;
using Bravo.Core.Hosting;

namespace Bravo.Core.Updates;

// Every installed version reads the version, download, and changelog members of the update feed and derives
// the name of its release file with the suffixes below. Never change the member names, their JSON types, or
// the suffixes, and publish every release under all six file names.
/// <summary>
/// Represents the release that the update feed describes.
/// </summary>
internal sealed record ProductRelease
{
    private const string FrameworkDependentSuffix = "-frameworkdependent";
    private const string PerUserSuffix = "-userinstaller";
    private const string PortableSuffix = "-portable";
    private const string PortableExtension = ".zip";

    /// <summary>
    /// Gets the version of the release, which is its four-part file version.
    /// </summary>
    public required Version Version { get; init; }

    /// <summary>
    /// Gets the URL of the per-machine MSI package that includes the .NET runtime.
    /// </summary>
    public required Uri DownloadAddress { get; init; }

    /// <summary>
    /// Gets the URL of the release notes.
    /// </summary>
    public required Uri ReleaseNotesAddress { get; init; }

    /// <summary>
    /// Parses the update feed, which is a JSON object with the string members <c>version</c>, <c>download</c>,
    /// and <c>changelog</c>.
    /// </summary>
    /// <remarks>
    /// Other members are ignored. <c>version</c> must have two to four numeric components. The web UI opens
    /// <c>download</c> and <c>changelog</c> in the default browser, so each must be a URL on a trusted site.
    /// </remarks>
    /// <returns><see langword="true"/> if <paramref name="json"/> is a valid update feed.</returns>
    public static bool TryParse(string json, [NotNullWhen(true)] out ProductRelease? release)
    {
        ArgumentNullException.ThrowIfNull(json);

        release = null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !Version.TryParse(GetString(root, "version"), out var version)
                || !TryGetTrustedUri(root, "download", out var downloadAddress)
                || !TryGetTrustedUri(root, "changelog", out var releaseNotesAddress))
            {
                return false;
            }

            release = new ProductRelease
            {
                Version = version,
                DownloadAddress = downloadAddress,
                ReleaseNotesAddress = releaseNotesAddress,
            };

            return true;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // GetString throws InvalidOperationException for an escaped surrogate that has no pair.
            return false;
        }
    }

    /// <summary>
    /// Gets the URL of the release file for a copy of the application of the specified kind.
    /// </summary>
    /// <remarks>
    /// The URL is <see cref="DownloadAddress"/> with a different file name. For example,
    /// <c>Bravo.1.1.0.x64.msi</c> becomes <c>Bravo.1.1.0.x64-frameworkdependent-userinstaller.msi</c> for a
    /// per-user installation without the .NET runtime, and <c>Bravo.1.1.0.x64-portable.zip</c> for a copy with the
    /// runtime that no MSI package installed.
    /// </remarks>
    public Uri GetFileAddress(InstallationContext installationContext, bool isSelfContained)
    {
        var path = DownloadAddress.LocalPath;
        var extension = Path.GetExtension(path);
        var name = path[..^extension.Length];

        if (!isSelfContained)
        {
            name += FrameworkDependentSuffix;
        }

        if (installationContext == InstallationContext.PerUser)
        {
            name += PerUserSuffix;
        }
        else if (installationContext == InstallationContext.None)
        {
            name += PortableSuffix;
            extension = PortableExtension;
        }

        return new UriBuilder(DownloadAddress) { Path = name + extension }.Uri;
    }

    private static string? GetString(JsonElement root, string propertyName)
    {
        return root.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static bool TryGetTrustedUri(JsonElement root, string propertyName, [NotNullWhen(true)] out Uri? uri)
    {
        return Uri.TryCreate(GetString(root, propertyName), UriKind.Absolute, out uri) && TrustedSites.Contains(uri);
    }
}
