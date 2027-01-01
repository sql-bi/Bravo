using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Mime;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Policies;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Calls the Power BI service.
/// </summary>
/// <remarks>
/// Microsoft doesn't document these calls and can change them without notice, so <see cref="ServiceResponseReader"/>
/// validates every response.
/// </remarks>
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
                using var request = CreateRequest(HttpMethod.Post, DiscoveryAddress.Value, path);
                using var response = await _httpClient.SendAsync(request, cancellationToken);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    continue;
                }

                var discovery = await ServiceResponseReader.ReadAsync<DiscoveryResponse>(response, cancellationToken);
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
            using var request = CreateRequest(HttpMethod.Put, token.Cloud.BackendAddress, Path, token);
            request.Content = new StringContent("{}", Encoding.UTF8, MediaTypeNames.Application.Json);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var cluster = await ServiceResponseReader.ReadAsync<ClusterResponse>(response, cancellationToken);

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
            using var request = CreateRequest(HttpMethod.Get, token.Cloud.BackendAddress, path, token);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            await ServiceResponseReader.EnsureSuccessAsync(response, cancellationToken);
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
    /// Returns the semantic models that the user can see.
    /// </summary>
    public Task<Result<ServiceSemanticModel[]>> GetSemanticModelsAsync(
        Uri clusterAddress,
        ServiceToken token,
        CancellationToken cancellationToken)
    {
        return RunAsync<ServiceSemanticModel[]>(async () =>
        {
            const string Path = "metadata/v202303/gallery/sharedDatasets";
            var datasets = await GetAsync<SharedDataset[]>(clusterAddress, Path, token, cancellationToken);

            return datasets.Select(dataset => dataset.ToServiceSemanticModel()).ToArray();
        });
    }

    /// <summary>
    /// Returns the information that Bravo needs to connect to a semantic model.
    /// </summary>
    public Task<Result<ServiceSemanticModelDetails>> GetSemanticModelDetailsAsync(
        string id,
        Uri clusterAddress,
        ServiceToken token,
        CancellationToken cancellationToken)
    {
        return RunAsync<ServiceSemanticModelDetails>(async () =>
        {
            var path = $"metadata/v202601/models/{Uri.EscapeDataString(id)}/workspaceandmodel";
            try
            {
                var response = await GetAsync<WorkspaceAndModel>(clusterAddress, path, token, cancellationToken);

                return response.ToServiceSemanticModelDetails(token.Cloud.BackendAddress);
            }
            catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
            {
                return ServiceErrors.SemanticModelNotFound(exception);
            }
        });
    }

    private async Task<T> GetAsync<T>(
        Uri baseAddress,
        string path,
        ServiceToken token,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, baseAddress, path, token);
        using var response = await _httpClient.SendAsync(request, cancellationToken);

        return await ServiceResponseReader.ReadAsync<T>(response, cancellationToken);
    }

    /// <summary>
    /// Creates a request, with a token if the call needs one. Never put the token in the client's default headers,
    /// because they're sent to every cloud.
    /// </summary>
    private static HttpRequestMessage CreateRequest(
        HttpMethod method,
        Uri baseAddress,
        string path,
        ServiceToken? token = null)
    {
        var request = new HttpRequestMessage(method, new Uri(baseAddress, path));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
        }

        return request;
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
            return ServiceErrors.FromRequestException(exception);
        }
        catch (TaskCanceledException exception) when (exception.InnerException is TimeoutException)
        {
            return ServiceErrors.NotResponding(exception);
        }
        catch (InvalidDataException exception)
        {
            return ServiceErrors.UnexpectedResponse(exception);
        }
    }

    private sealed record ClusterResponse(Uri? FixedClusterUri = null);

    private sealed record DiscoveryResponse(DiscoveredEnvironment[]? Environments = null);

    private sealed record DiscoveredEnvironment(
        string CloudName,
        DiscoveredClient[]? Clients = null,
        DiscoveredService[]? Services = null)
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

    private sealed record DiscoveredClient(string? Name = null, string? AppId = null);

    private sealed record DiscoveredService(
        string? Name = null,
        Uri? Endpoint = null,
        string? ResourceId = null);

    private sealed record SharedDataset(
        SharedDatasetModel Model,
        string? WorkspaceName = null,
        GalleryItem? GalleryItem = null)
    {
        public ServiceSemanticModel ToServiceSemanticModel()
        {
            return new ServiceSemanticModel(
                Model.DbName,
                Model.DisplayName,
                WorkspaceName,
                Model.CreatorUser?.FullName,
                GalleryItem?.Endorsement ?? ServiceEndorsement.None,
                Model.ServerConnectionString);
        }
    }

    private sealed record SharedDatasetModel(
        string DbName,
        string DisplayName,
        CreatorUser? CreatorUser = null,
        string? OnPremModelConnectionString = null)
    {
        public string? ServerConnectionString =>
            string.IsNullOrEmpty(OnPremModelConnectionString) ? null : OnPremModelConnectionString;
    }

    private sealed record CreatorUser(string? GivenName = null, string? FamilyName = null)
    {
        public string FullName => $"{GivenName} {FamilyName}".Trim();
    }

    private sealed record GalleryItem(int Stage = 0)
    {
        public ServiceEndorsement Endorsement => Stage switch
        {
            1 => ServiceEndorsement.Promoted,
            2 => ServiceEndorsement.Certified,
            _ => ServiceEndorsement.None,
        };
    }

    private sealed record WorkspaceAndModel(Workspace Workspace, WorkspaceModel Model)
    {
        public ServiceSemanticModelDetails ToServiceSemanticModelDetails(Uri backendAddress)
        {
            return new ServiceSemanticModelDetails(
                Model.DatabaseName,
                Model.DisplayName,
                Workspace.Name,
                GetMetadataAccess(),
                Workspace.IsXmlaEndpointReadOnly,
                backendAddress);
        }

        private ServiceMetadataAccess GetMetadataAccess()
        {
            // Check this first: the service reports the endpoint as turned on even in a workspace that has none.
            if (!Workspace.HasXmlaEndpoint)
            {
                return ServiceMetadataAccess.XmlaNotSupported;
            }

            if (Workspace.IsXmlaEndpointOff)
            {
                return ServiceMetadataAccess.XmlaDisabled;
            }

            return Model.IsWritable ? ServiceMetadataAccess.Granted : ServiceMetadataAccess.WritePermissionRequired;
        }
    }

    private sealed record Workspace(string Name, string Type, string CapacitySkuTier, int XmlaEndpointSettings)
    {
        /// <summary>
        /// Gets a value indicating whether the workspace has an XMLA endpoint that Bravo can use. Workspaces on the
        /// capacity that all organizations share have none. For a personal workspace, Bravo would need a newer version
        /// of the client libraries.
        /// </summary>
        public bool HasXmlaEndpoint => CapacitySkuTier != "SharedOnPremium" && Type != "MyFolder";

        public bool IsXmlaEndpointOff => XmlaEndpointSettings == 0;

        public bool IsXmlaEndpointReadOnly => XmlaEndpointSettings == 1;
    }

    private sealed record WorkspaceModel(string DatabaseName, string DisplayName, int Permissions)
    {
        private const int WritePermission = 2;

        public bool IsWritable => (Permissions & WritePermission) != 0;
    }
}
