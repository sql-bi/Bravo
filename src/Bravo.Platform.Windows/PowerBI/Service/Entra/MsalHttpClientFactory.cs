using System.Net.Http;
using Microsoft.Identity.Client;

namespace Bravo.Platform.Windows.PowerBI.Service.Entra;

// The sign-in library requests a client for every request, never disposes it, and must not get a new handler each
// time (https://learn.microsoft.com/entra/msal/dotnet/advanced/httpclient). So it always gets the single client
// that the host created with IHttpClientFactory, whose handler recycles its pooled connections on its own.
/// <summary>
/// Gives the sign-in library the host's HTTP client, so that its requests to Microsoft Entra ID use the proxy
/// settings and fail with a <see cref="Core.Network.NetworkFailure"/> error code when they don't reach the server.
/// </summary>
/// <remarks>
/// The Windows broker and the system browser send their own requests, which follow the Windows proxy settings.
/// </remarks>
internal sealed class MsalHttpClientFactory(HttpClient httpClient) : IMsalHttpClientFactory
{
    private readonly HttpClient _httpClient = httpClient;

    public HttpClient GetHttpClient()
    {
        return _httpClient;
    }
}
