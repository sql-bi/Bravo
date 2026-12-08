using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBIService;
using Microsoft.Win32;

namespace Bravo.Platform.Windows.PowerBIService;

/// <summary>
/// Sends requests to the global endpoint of the Power BI service: the discovery of an account's environments, the
/// lookup of its tenant's cluster, and the account picture.
/// </summary>
/// <remarks>
/// The host creates the <see cref="HttpClient"/> with <c>IHttpClientFactory</c>, so the requests go through the
/// proxy that the user settings specify, and a request that doesn't reach the service fails with a network error
/// code.
/// </remarks>
public sealed class PowerBIGlobalServiceClient : IPowerBIGlobalServiceClient
{
    // The global endpoint of the commercial cloud discovers the environments of an account in any cloud.
    private static readonly Uri s_defaultDiscoveryAddress = new("https://api.powerbi.com/");

    // The discovery API versions, newest first. The service returns 404 for a version that it doesn't offer to the
    // account, and for every version if it doesn't know the account.
    private static readonly ImmutableArray<string> s_discoveryVersions = ["v202408", "v202003"];

    // The clouds that Microsoft uses to develop and test the service. The discovery also returns them for some
    // accounts, but no user of the application signs in to them.
    private static readonly FrozenSet<string> s_internalClouds =
        FrozenSet.ToFrozenSet(["OneBox", "DAILY", "Int3", "PpeCloud", "DXT"], StringComparer.OrdinalIgnoreCase);

    // Microsoft documents the registry value that sends the discovery requests of Power BI Desktop to the global
    // endpoint of another cloud, such as a US Government cloud, in these two keys:
    // https://github.com/microsoft/Federal-Business-Applications/tree/main/whitepapers/power-bi-registry-settings
    // The application reads the same value, so one setting configures both programs. The value can also be in the
    // other registry view, depending on the program that wrote it, and a value that a policy deployed comes first.
    private const string DiscoveryUrlValueName = "PowerBIDiscoveryUrl";
    private static readonly ImmutableArray<string> s_discoveryUrlKeyNames =
    [
        @"SOFTWARE\Policies\Microsoft\Microsoft Power BI",
        @"SOFTWARE\WOW6432Node\Policies\Microsoft\Microsoft Power BI",
        @"SOFTWARE\Microsoft\Microsoft Power BI",
        @"SOFTWARE\WOW6432Node\Microsoft\Microsoft Power BI",
    ];

    // Far larger than any account picture. The limit exists because the web UI keeps the picture in its storage.
    private const int MaxPictureLength = 1024 * 1024;

    private readonly HttpClient _httpClient;
    private readonly Func<string?> _readDiscoveryUrl;

    /// <summary>
    /// Initializes a new instance of the <see cref="PowerBIGlobalServiceClient"/> class.
    /// </summary>
    /// <param name="httpClient">The client that sends the requests, created with <c>IHttpClientFactory</c>.</param>
    public PowerBIGlobalServiceClient(HttpClient httpClient)
        : this(httpClient, ReadDiscoveryUrl)
    {
    }

    // Tests pass a function that stands in for the registry of the computer.
    internal PowerBIGlobalServiceClient(HttpClient httpClient, Func<string?> readDiscoveryUrl)
    {
        _httpClient = httpClient;
        _readDiscoveryUrl = readDiscoveryUrl;
    }

    public async Task<IReadOnlyList<PowerBIEnvironment>> DiscoverEnvironmentsAsync(string email, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(email);

        // Read the registry at every discovery, so that a value that an administrator deploys takes effect without
        // a restart.
        var discoveryAddress = GetDiscoveryAddress(_readDiscoveryUrl());

        foreach (var version in s_discoveryVersions)
        {
            var uri = new Uri(
                discoveryAddress, $"powerbi/globalservice/{version}/environments/discover?user={Uri.EscapeDataString(email)}");
            using var response = await _httpClient
                .SendToPowerBIAsync(HttpMethod.Post, uri, accessToken: null, content: null, cancellationToken)
                .ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                continue;
            }

            var discovery = await response.ReadPowerBIJsonAsync<DiscoveryResponse>(cancellationToken).ConfigureAwait(false);

            return CreateEnvironments(discovery);
        }

        return [];
    }

    public async Task<Uri> GetClusterAddressAsync(
        PowerBIEnvironment environment,
        PowerBIAccessToken accessToken,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(accessToken);

        var uri = new Uri(environment.ServiceAddress, "spglobalservice/GetOrInsertClusterUrisByTenantlocation");

        // The service expects a JSON content type with an empty body.
        var content = new StringContent(string.Empty, Encoding.UTF8, "application/json");
        using var response = await _httpClient
            .SendToPowerBIAsync(HttpMethod.Put, uri, accessToken, content, cancellationToken)
            .ConfigureAwait(false);

        // Statuses 401 and 403 fail like any other unexpected status, because they don't mean that the account must
        // sign in again. An account without a Power BI license gets them too, and it would be asked to sign in
        // again and again.
        var cluster = await response.ReadPowerBIJsonAsync<TenantCluster>(cancellationToken).ConfigureAwait(false);

        // Every later request sends the account's access token to this address, so it must be an https address.
        return ParseHttpsUri(cluster?.FixedClusterUri) ?? throw new BravoException(
            ErrorCode.ServiceRequestFailed, "The Power BI service didn't return the https address of the tenant's cluster.");
    }

    public async Task<string?> GetAccountPictureAsync(PowerBIProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var accessToken = await profile.Credential.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        var userId = Uri.EscapeDataString(profile.Account.UserPrincipalName);
        var uri = new Uri(profile.Environment.ServiceAddress, $"powerbi/version/201606/resource/userPhoto/?userId={userId}");
        using var response = await _httpClient
            .SendToPowerBIAsync(HttpMethod.Get, uri, accessToken, content: null, cancellationToken)
            .ConfigureAwait(false);

        // Any other status means that there's no picture. The service returns an error status for an account
        // without a picture, which isn't worth an error.
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var picture = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);

        return picture.Length <= MaxPictureLength && GetPictureMediaType(picture) is { } mediaType
            ? $"data:{mediaType};base64,{Convert.ToBase64String(picture)}"
            : null;
    }

    /// <summary>
    /// Returns the first <c>PowerBIDiscoveryUrl</c> value under the specified root key, or <see langword="null"/>
    /// if no value is configured.
    /// </summary>
    /// <exception cref="BravoException">
    /// A key exists but can't be read. The error code is <see cref="ErrorCode.ServiceRequestFailed"/>.
    /// </exception>
    internal static string? ReadDiscoveryUrl(RegistryKey root)
    {
        try
        {
            foreach (var keyName in s_discoveryUrlKeyNames)
            {
                using var key = root.OpenSubKey(keyName);
                if (key?.GetValue(DiscoveryUrlValueName) is string { Length: > 0 } value)
                {
                    return value;
                }
            }

            return null;
        }
        catch (Exception exception) when (exception is SecurityException or IOException or UnauthorizedAccessException)
        {
            // An unreadable value isn't the same as no value. The discovery would go to the commercial cloud from a
            // computer that an organization configured for another cloud.
            throw new BravoException(
                ErrorCode.ServiceRequestFailed,
                "The Power BI service address that is configured for this computer (PowerBIDiscoveryUrl) can't be read from the registry.",
                exception);
        }
    }

    private static string? ReadDiscoveryUrl()
    {
        // The 64-bit view names the keys of the 32-bit view under WOW6432Node.
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

        return ReadDiscoveryUrl(root);
    }

    private static Uri GetDiscoveryAddress(string? configuredUrl)
    {
        if (string.IsNullOrWhiteSpace(configuredUrl))
        {
            return s_defaultDiscoveryAddress;
        }

        // Don't fall back to the commercial cloud when the configured address can't be used. An organization
        // configures one so that its computers never contact the commercial cloud.
        return ParseHttpsUri(configuredUrl.Trim()) ?? throw new BravoException(
            ErrorCode.ServiceRequestFailed,
            "The Power BI service address that is configured for this computer (PowerBIDiscoveryUrl) isn't an https address.");
    }

    private static List<PowerBIEnvironment> CreateEnvironments(DiscoveryResponse? discovery)
    {
        if (discovery?.Environments is not { } clouds)
        {
            throw new BravoException(ErrorCode.ServiceRequestFailed, "The Power BI service returned no list of environments.");
        }

        var environments = new List<PowerBIEnvironment>();
        foreach (var cloud in clouds)
        {
            if (cloud?.CloudName is not { Length: > 0 } name || s_internalClouds.Contains(name))
            {
                continue;
            }

            var entra = cloud.Services?.FirstOrDefault(service => IsNamed(service?.Name, "aad"));
            var powerBI = cloud.Services?.FirstOrDefault(service => IsNamed(service?.Name, "powerbi-backend"));

            // Sign in with the application registration of Power BI Desktop. It already has the permissions on the
            // Power BI service, and it doesn't need admin consent in each tenant.
            var client = cloud.Clients?.FirstOrDefault(candidate => IsNamed(candidate?.Name, "powerbi-desktop"));

            // An environment that lacks any of these can't be signed in to.
            if (ParseHttpsUri(entra?.Endpoint) is not { } authority
                || ParseHttpsUri(powerBI?.Endpoint) is not { } serviceAddress
                || powerBI?.ResourceId is not { Length: > 0 } resource
                || client?.AppId is not { Length: > 0 } clientId)
            {
                continue;
            }

            environments.Add(new PowerBIEnvironment
            {
                Name = name,
                Description = GetDescription(name),
                Authority = authority,
                ClientId = clientId,
                Resource = resource,
                ServiceAddress = serviceAddress,
            });
        }

        return environments;
    }

    private static bool IsNamed(string? name, string expected)
    {
        return string.Equals(name, expected, StringComparison.OrdinalIgnoreCase);
    }

    // The text that a user who belongs to more than one cloud sees for each one. An unknown cloud is shown under the
    // name that the service returns.
    private static string GetDescription(string cloudName)
    {
        return cloudName.ToUpperInvariant() switch
        {
            "GLOBALCLOUD" => "Power BI",
            "CHINACLOUD" => "Power BI China (operated by 21Vianet)",
            "USGOVCLOUD" => "Power BI for US Government",
            "USGOVDODL4CLOUD" => "Power BI for US Government (L4)",
            "USGOVDODL5CLOUD" => "Power BI for US Government (L5)",
            _ => cloudName,
        };
    }

    // Returns the address with a trailing slash, so that a relative address is appended to its path instead of
    // replacing the last segment.
    private static Uri? ParseHttpsUri(string? text)
    {
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        return uri.AbsoluteUri.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");
    }

    // The media type comes from the bytes, never from a response header, and only the four raster formats below are
    // accepted, because the web UI sets the URL as the source of an image element.
    private static string? GetPictureMediaType(ReadOnlySpan<byte> picture)
    {
        if (picture.StartsWith<byte>([0xFF, 0xD8, 0xFF]))
        {
            return "image/jpeg";
        }

        if (picture.StartsWith<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return "image/png";
        }

        if (picture.StartsWith("GIF87a"u8) || picture.StartsWith("GIF89a"u8))
        {
            return "image/gif";
        }

        return picture.StartsWith("BM"u8) ? "image/bmp" : null;
    }

    private sealed record DiscoveryResponse(IReadOnlyList<CloudEnvironment?>? Environments);

    private sealed record CloudEnvironment(
        string? CloudName,
        IReadOnlyList<CloudService?>? Services,
        IReadOnlyList<CloudClient?>? Clients);

    private sealed record CloudService(string? Name, string? Endpoint, string? ResourceId);

    private sealed record CloudClient(string? Name, string? AppId);

    private sealed record TenantCluster([property: JsonPropertyName("FixedClusterUri")] string? FixedClusterUri);
}
