using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for the Power BI service under <see cref="HttpClient"/>, so that no test sends anything to it. A request
/// to any other address throws.
/// </summary>
internal sealed class FakeServiceHandler : HttpMessageHandler
{
    private const string ClientId = "desktop-app";
    private const string ClusterHost = "cluster.example";
    private const string ClusterPath = "/spglobalservice/GetOrInsertClusterUrisByTenantlocation";
    private const string DiscoveryPath = "/environments/discover";
    private const string PhotoPath = "/powerbi/version/201606/resource/userPhoto/";
    private const string ResourceId = "https://resource.example/api";
    private const string SemanticModelPath = "/metadata/v202601/models/";
    private const string SemanticModelsPath = "/metadata/v202303/gallery/sharedDatasets";
    private const string SignInAddress = "https://sign-in.example/organizations";

    private readonly ConcurrentQueue<Request> _requests = new();

    /// <summary>
    /// The clouds of the accounts that aren't in <see cref="CloudsOfAccounts"/>. An account whose name starts with
    /// "unknown" has none.
    /// </summary>
    public string[] Clouds { get; set; } = ["GlobalCloud"];

    public Dictionary<string, string[]> CloudsOfAccounts { get; } = [];

    /// <summary>
    /// What the calls to these paths throw or answer, instead of what they usually do.
    /// </summary>
    public Func<HttpResponseMessage>? Cluster { get; set; }

    public Func<HttpResponseMessage>? Discovery { get; set; }

    public Func<HttpResponseMessage>? Photo { get; set; }

    public Func<HttpResponseMessage>? SemanticModel { get; set; }

    public Func<HttpResponseMessage>? SemanticModelList { get; set; }

    /// <summary>
    /// The semantic models that every account can see.
    /// </summary>
    public SampleSemanticModel[] SemanticModels { get; set; } =
    [
        new("11111111-0000-0000-0000-000000000000", "Sales"),
        new("22222222-0000-0000-0000-000000000000", "Budget")
        {
            WorkspaceName = "Marketing",
            CapacitySkuTier = "SharedOnPremium",
        },
    ];

    /// <summary>
    /// The accounts whose discovery waits until a test removes them.
    /// </summary>
    public ConcurrentDictionary<string, bool> SlowAccounts { get; } = new();

    public IReadOnlyList<Request> Requests => [.. _requests];

    public static byte[] PhotoData { get; } =
        Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");

    /// <summary>
    /// Creates the cloud that Bravo finds in the answer of the service.
    /// </summary>
    public static ServiceCloud CreateCloud(string name)
    {
        return new ServiceCloud(
            name,
            new Uri(SignInAddress),
            ClientId,
            new Uri(GetBackendAddress(name)),
            ResourceId);
    }

    public static HttpResponseMessage CreatePhotoResponse()
    {
        var content = new ByteArrayContent(PhotoData);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/gif");

        return new HttpResponseMessage
        {
            Content = content,
        };
    }

    public static string GetBackendAddress(string cloudName)
    {
        return $"https://{cloudName.ToLowerInvariant()}.example";
    }

    public static HttpResponseMessage CreateResponse<T>(T value)
    {
        return new HttpResponseMessage
        {
            Content = JsonContent.Create(value),
        };
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = await GetResponseAsync(request, cancellationToken);
        response.RequestMessage = request;

        return response;
    }

    private async Task<HttpResponseMessage> GetResponseAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var address = request.RequestUri!;
        _requests.Enqueue(new Request(request.Method, address, request.Headers.Authorization?.ToString()));
        var isBackend = CloudsOfAccounts.Values.Append(Clouds)
            .SelectMany(clouds => clouds)
            .Any(cloud => new Uri(GetBackendAddress(cloud)).Host == address.Host);

        if (address.AbsolutePath.EndsWith(DiscoveryPath, StringComparison.Ordinal))
        {
            return await DiscoverAsync(Uri.UnescapeDataString(address.Query["?user=".Length..]), cancellationToken);
        }

        if (isBackend && address.AbsolutePath == ClusterPath)
        {
            return Cluster?.Invoke() ?? CreateResponse(new { FixedClusterUri = $"https://{ClusterHost}/" });
        }

        if (isBackend && address.AbsolutePath == PhotoPath)
        {
            return Photo?.Invoke() ?? CreatePhotoResponse();
        }

        if (address.Host == ClusterHost && address.AbsolutePath == SemanticModelsPath)
        {
            return SemanticModelList?.Invoke()
                ?? CreateResponse(SemanticModels.Select(model => model.CreateListElement()));
        }

        if (address.Host == ClusterHost && address.AbsolutePath.StartsWith(SemanticModelPath, StringComparison.Ordinal))
        {
            var id = Uri.UnescapeDataString(address.Segments[4].TrimEnd('/'));

            return SemanticModel?.Invoke() ?? CreateSemanticModelResponse(id);
        }

        throw new InvalidOperationException($"No test expects a request to {address}.");
    }

    private static object CreateEnvironment(string cloudName)
    {
        return new
        {
            cloudName,
            clients = new[]
            {
                new { name = "powerbi-mobile", appId = "mobile-app" },
                new { name = "powerbi-desktop", appId = ClientId },
            },
            services = new[]
            {
                CreateService("aad", "https://sign-in.example/common", ""),
                CreateService("aad-organizations", SignInAddress, ""),
                CreateService("powerbi-backend", GetBackendAddress(cloudName), ResourceId),
            },
        };

        static object CreateService(string name, string endpoint, string resourceId)
        {
            return new { name, endpoint, resourceId };
        }
    }

    private HttpResponseMessage CreateSemanticModelResponse(string id)
    {
        return SemanticModels.FirstOrDefault(model => model.Id == id) is { } model
            ? CreateResponse(model.CreateDetails())
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private async Task<HttpResponseMessage> DiscoverAsync(string email, CancellationToken cancellationToken)
    {
        while (SlowAccounts.ContainsKey(email))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
        }

        if (Discovery is not null)
        {
            return Discovery();
        }

        return email.StartsWith("unknown", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : CreateResponse(new { environments = GetClouds(email).Select(CreateEnvironment) });
    }

    private string[] GetClouds(string email)
    {
        return CloudsOfAccounts.GetValueOrDefault(email, Clouds);
    }

    internal sealed record Request(HttpMethod Method, Uri Address, string? Authorization);
}
