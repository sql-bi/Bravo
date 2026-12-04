using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;
using Microsoft.Extensions.Logging;

namespace Bravo.Platform.Windows.PowerBI.Service;

/// <summary>
/// Reads the signed-in account's semantic models over HTTP from the Power BI cluster that serves its tenant.
/// </summary>
/// <remarks>
/// It sends the same two requests as 1.0.x, so the list contains the same models. The host creates the
/// <see cref="HttpClient"/> with <c>IHttpClientFactory</c>, so the client uses the proxy settings, and a request
/// that doesn't reach the service fails with a <see cref="Core.Network.NetworkFailure"/> error code.
/// </remarks>
public sealed partial class HttpSemanticModelSource(HttpClient httpClient, ILogger<HttpSemanticModelSource> logger)
    : ISemanticModelSource
{
    private readonly HttpClient _httpClient = httpClient;
    private readonly ILogger<HttpSemanticModelSource> _logger = logger;

    public async Task<IReadOnlyList<SemanticModel>> ListAsync(ServiceSession session, CancellationToken cancellationToken)
    {
        var accessToken = await session.Credential.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);

        // Neither request needs the other's result, so they run concurrently.
        var workspaces = GetJsonAsync(session, "powerbi/databases/v201606/workspaces", accessToken, cancellationToken);
        var sharedModels = GetJsonAsync(session, "metadata/v201901/gallery/sharedDatasets", accessToken, cancellationToken);
        await Task.WhenAll(workspaces, sharedModels).ConfigureAwait(false);

        var (models, skippedCount) = SemanticModelListParser.Parse(
            await workspaces.ConfigureAwait(false),
            await sharedModels.ConfigureAwait(false));
        LogModelsListed(models.Count, skippedCount);

        return models;
    }

    private async Task<JsonElement> GetJsonAsync(
        ServiceSession session,
        string path,
        ServiceAccessToken accessToken,
        CancellationToken cancellationToken)
    {
        using var request = ServiceRequest.Create(HttpMethod.Get, new Uri(session.ClusterAddress, path), accessToken);
        using var response = await ServiceRequest.SendAsync(_httpClient, request, cancellationToken).ConfigureAwait(false);
        using var document = await ServiceRequest.ReadJsonAsync(response, cancellationToken).ConfigureAwait(false);

        // A clone outlives the document, so no caller has to dispose anything when the other request fails.
        return document.RootElement.Clone();
    }
}
