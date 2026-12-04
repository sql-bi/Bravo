using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Platform.Windows.PowerBI.Service;

/// <summary>
/// Reads the signed-in account's picture over HTTP from the Power BI service of its environment.
/// </summary>
/// <remarks>
/// The host creates the <see cref="HttpClient"/> with <c>IHttpClientFactory</c>, so the client uses the proxy
/// settings, and a request that doesn't reach the service fails with a
/// <see cref="Core.Network.NetworkFailure"/> error code.
/// </remarks>
public sealed class HttpAccountPictureSource(HttpClient httpClient) : IAccountPictureSource
{
    // A picture is a few kilobytes. A response that declares more than this limit is discarded.
    private const long MaxLength = 4 * 1024 * 1024;

    private readonly HttpClient _httpClient = httpClient;

    public async Task<byte[]?> GetPictureAsync(ServiceSession session, CancellationToken cancellationToken)
    {
        var accessToken = await session.Credential.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);

        var path = $"powerbi/version/201606/resource/userPhoto/?userId={Uri.EscapeDataString(session.Account.UserPrincipalName)}";
        using var request = ServiceRequest.Create(HttpMethod.Get, new Uri(session.Environment.ServiceAddress, path), accessToken);
        using var response = await ServiceRequest.SendAsync(_httpClient, request, cancellationToken).ConfigureAwait(false);

        // As in 1.0.x, any non-success status means "no picture". The service returns an error status for an
        // account without a picture, and a missing picture isn't worth showing the user an error.
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxLength)
        {
            return null;
        }

        return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
    }
}
