using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Platform.Windows.PowerBI.Service;

/// <summary>
/// Gets an account's environments and its tenant's cluster from the Power BI service over HTTP.
/// </summary>
/// <remarks>
/// The host creates the <see cref="HttpClient"/> with <c>IHttpClientFactory</c>, so the client uses the proxy
/// settings, and a request that doesn't reach the service fails with a
/// <see cref="Core.Network.NetworkFailure"/> error code.
/// </remarks>
public sealed class HttpServiceDiscovery : IServiceDiscovery
{
    // The discovery API versions, newest first. The service returns 404 for a version that it doesn't offer to
    // the account, and for every version if it doesn't know the account.
    private static readonly ImmutableArray<string> s_discoveryVersions = ["v202408", "v202003"];

    private readonly HttpClient _httpClient;
    private readonly Func<string?> _readConfiguredAddress;

    public HttpServiceDiscovery(HttpClient httpClient)
        : this(httpClient, PowerBIDiscoveryRegistry.ReadAddress)
    {
    }

    // For tests, which supply the address instead of reading the computer's registry.
    internal HttpServiceDiscovery(HttpClient httpClient, Func<string?> readConfiguredAddress)
    {
        _httpClient = httpClient;
        _readConfiguredAddress = readConfiguredAddress;
    }

    public async Task<IReadOnlyList<ServiceEnvironment>> DiscoverEnvironmentsAsync(string email, CancellationToken cancellationToken)
    {
        // Read the registry at every discovery, so a value that an administrator deploys takes effect without
        // restarting the application.
        var serviceAddress = ServiceDiscoveryAddress.Resolve(_readConfiguredAddress());

        foreach (var version in s_discoveryVersions)
        {
            var path = $"powerbi/globalservice/{version}/environments/discover?user={Uri.EscapeDataString(email)}";
            using var request = ServiceRequest.Create(HttpMethod.Post, new Uri(serviceAddress, path));
            using var response = await ServiceRequest.SendAsync(_httpClient, request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                continue;
            }

            using var document = await ServiceRequest.ReadJsonAsync(response, cancellationToken).ConfigureAwait(false);

            return ServiceEnvironmentParser.Parse(document.RootElement);
        }

        return [];
    }

    public async Task<Uri> GetClusterAddressAsync(
        ServiceEnvironment environment,
        ServiceAccessToken accessToken,
        CancellationToken cancellationToken)
    {
        var address = new Uri(environment.ServiceAddress, "spglobalservice/GetOrInsertClusterUrisByTenantlocation");
        using var request = ServiceRequest.Create(HttpMethod.Put, address, accessToken);

        // The service expects a JSON content type with an empty body.
        request.Content = new StringContent(string.Empty, Encoding.UTF8, "application/json");

        using var response = await ServiceRequest.SendAsync(_httpClient, request, cancellationToken).ConfigureAwait(false);

        // 401 and 403 fail like any other unexpected status. They don't mean a missing sign-in: an account without
        // a Power BI license gets them too, and prompting it to sign in again would loop forever.
        using var document = await ServiceRequest.ReadJsonAsync(response, cancellationToken).ConfigureAwait(false);

        return ParseClusterAddress(document.RootElement);
    }

    private static Uri ParseClusterAddress(JsonElement root)
    {
        // Every later request sends the account's access token to this address, so it must use https.
        var address = ServiceRequest.ParseHttpsUri(ServiceRequest.GetString(root, "FixedClusterUri"));

        return address ?? throw new BravoException(
            ErrorCode.ServiceRequestFailed,
            "The Power BI service did not return the cluster address of the tenant.");
    }
}
