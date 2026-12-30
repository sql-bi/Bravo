using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Policies;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Calls the Power BI service.
/// </summary>
internal sealed class ServiceClient(HttpClient httpClient, ApplicationPolicies policies)
{
    private static readonly Uri s_defaultDiscoveryAddress = new("https://api.powerbi.com");

    // The service returns 404 for an unknown account, and also for an API version that a cloud doesn't support yet.
    private static readonly string[] s_discoveryVersions = ["v202408", "v202003"];

    // Clouds that only Microsoft uses.
    private static readonly HashSet<string> s_internalClouds =
        new(["DAILY", "DXT", "Int3", "OneBox", "PpeCloud"], StringComparer.OrdinalIgnoreCase);

    private readonly HttpClient _httpClient = httpClient;

    /// <summary>
    /// Gets the address that <see cref="DiscoverCloudsAsync"/> asks, or the error that keeps the user from signing in.
    /// </summary>
    public Result<Uri> DiscoveryAddress { get; } = policies.PowerBIDiscoveryAddress ?? s_defaultDiscoveryAddress;

    /// <summary>
    /// Returns the clouds that an account belongs to, or <see cref="ServiceErrors.AccountNotFound"/> if there are none.
    /// </summary>
    public Task<Result<ServiceCloud[]>> DiscoverCloudsAsync(string email, CancellationToken cancellationToken)
    {
        return RunAsync<ServiceCloud[]>(async () =>
        {
            if (!DiscoveryAddress.IsSuccess)
            {
                return DiscoveryAddress.Error;
            }

            foreach (var version in s_discoveryVersions)
            {
                var path = $"powerbi/globalservice/{version}/environments/discover?user={Uri.EscapeDataString(email)}";
                using var response = await _httpClient.PostAsync(
                    new Uri(DiscoveryAddress.Value, path),
                    content: null,
                    cancellationToken);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    continue;
                }

                var discovery = await ReadAsync<DiscoveryResponse>(response, cancellationToken);
                var clouds = (discovery.Environments ?? [])
                    .Where(environment => !s_internalClouds.Contains(environment.CloudName))
                    .Select(environment => environment.ToServiceCloud())
                    .ToArray();

                return clouds is [] ? ServiceErrors.AccountNotFound : clouds;
            }

            return ServiceErrors.AccountNotFound;
        });
    }

    /// <summary>
    /// Returns the address of the cluster that serves the user's organization.
    /// </summary>
    public Task<Result<Uri>> GetClusterAddressAsync(ServiceToken token, CancellationToken cancellationToken)
    {
        return RunAsync<Uri>(async () =>
        {
            const string Path = "spglobalservice/GetOrInsertClusterUrisByTenantlocation";
            using var request = CreateRequest(HttpMethod.Put, Path, token);
            request.Content = new StringContent("{}", Encoding.UTF8, MediaTypeNames.Application.Json);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var cluster = await ReadAsync<ClusterResponse>(response, cancellationToken);

            return cluster.FixedClusterUri is { IsHttps: true } address
                ? address
                : throw new InvalidDataException("The service returned no valid address for the cluster.");
        });
    }

    /// <summary>
    /// Returns the photo of the token's account, or <see langword="null"/> if it has none or the service doesn't return
    /// it.
    /// </summary>
    public async Task<ServicePhoto?> GetPhotoAsync(ServiceToken token, CancellationToken cancellationToken)
    {
        var result = await RunAsync<ServicePhoto>(async () =>
        {
            var path = $"powerbi/version/201606/resource/userPhoto/?userId={Uri.EscapeDataString(token.Email)}";
            using var request = CreateRequest(HttpMethod.Get, path, token);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            var contentType = response.Content.Headers.ContentType?.MediaType;
            if (contentType is null || !contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("The service returned something other than an image.");
            }

            return new ServicePhoto(contentType, await response.Content.ReadAsByteArrayAsync(cancellationToken));
        });

        return result.IsSuccess ? result.Value : null;
    }

    /// <summary>
    /// Creates a request to the cloud that the token belongs to. Never put a token in the client's default headers,
    /// which go to every cloud.
    /// </summary>
    private static HttpRequestMessage CreateRequest(HttpMethod method, string path, ServiceToken token)
    {
        return new HttpRequestMessage(method, new Uri(token.Cloud.BackendAddress, path))
        {
            Headers =
            {
                Authorization = new AuthenticationHeaderValue("Bearer", token.Value),
            },
        };
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
            ?? throw new InvalidDataException("The service returned an empty response.");
    }

    private static async Task<Result<T>> RunAsync<T>(Func<Task<Result<T>>> operation)
        where T : notnull
    {
        try
        {
            return await operation();
        }
        catch (HttpRequestException exception)
        {
            return ServiceErrors.RequestFailed(exception);
        }
        catch (TaskCanceledException exception) when (exception.InnerException is TimeoutException)
        {
            return ServiceErrors.NotResponding(exception);
        }
        catch (Exception exception) when (exception is InvalidDataException or JsonException)
        {
            return ServiceErrors.ServiceUnavailable(exception);
        }
    }

    private sealed record ClusterResponse(Uri? FixedClusterUri);

    private sealed record DiscoveryResponse(DiscoveredEnvironment[]? Environments);

    private sealed record DiscoveredEnvironment(
        string CloudName,
        DiscoveredClient[]? Clients,
        DiscoveredService[]? Services)
    {
        public ServiceCloud ToServiceCloud()
        {
            // Bravo has no identity of its own, so it signs in as Power BI Desktop.
            var client = Clients?.FirstOrDefault(client => client.Name == "powerbi-desktop");
            // This one refuses personal accounts, which Power BI doesn't support.
            var signInService = Services?.FirstOrDefault(service => service.Name == "aad-organizations");
            var backend = Services?.FirstOrDefault(service => service.Name == "powerbi-backend");
            if (client?.AppId is null
                || signInService?.Endpoint is not { IsHttps: true }
                || backend is not { Endpoint: { IsHttps: true }, ResourceId: not null })
            {
                throw new InvalidDataException($"The service returned incomplete data for the cloud '{CloudName}'.");
            }

            return new ServiceCloud(
                CloudName,
                signInService.Endpoint,
                client.AppId,
                backend.Endpoint,
                backend.ResourceId);
        }
    }

    private sealed record DiscoveredClient(string? Name, string? AppId);

    private sealed record DiscoveredService(string? Name, Uri? Endpoint, string? ResourceId);
}
