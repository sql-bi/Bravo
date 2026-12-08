using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Network;
using Bravo.Core.PowerBIService;

namespace Bravo.Platform.Windows.PowerBIService;

/// <summary>
/// Provides the methods that send requests to the Power BI service and read its responses, with the rules that every
/// request follows.
/// </summary>
internal static class PowerBIHttpClientExtensions
{
    // The service doesn't document its responses. The records that describe them declare only the members that
    // the application reads, all nullable, so that a member that is missing or new never fails the read. The
    // names are case-sensitive, and numbers are never read from strings.
    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// Sends a request to the Power BI service and returns the response, whatever its status.
    /// </summary>
    /// <exception cref="BravoException">
    /// The request failed. The error code is <see cref="ErrorCode.ServiceRequestFailed"/> if the address isn't an
    /// <c>https</c> address or the request failed for a reason that has no network error code, or a network error
    /// code if the request didn't reach the service or the service didn't respond in time.
    /// </exception>
    public static async Task<HttpResponseMessage> SendToPowerBIAsync(
        this HttpClient httpClient,
        HttpMethod method,
        Uri uri,
        PowerBIAccessToken? accessToken,
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        // The address can come from a response of the service, such as the cluster address. Whatever its source,
        // an access token is never sent without TLS.
        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new BravoException(
                ErrorCode.ServiceRequestFailed, $"The Power BI service address at {uri.Host} isn't an https address.");
        }

        using var request = new HttpRequestMessage(method, uri) { Content = content };
        if (accessToken is not null)
        {
            // Set the token on the request only, never as a default header of the client, which other requests
            // share.
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken.Token);
        }

        try
        {
            return await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new BravoException(
                ErrorCode.ServiceRequestFailed, $"The request to the Power BI service at {uri.Host} failed.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The caller didn't cancel the request, so HttpClient.Timeout elapsed.
            throw NetworkFailure.CreateTimeout(uri, exception);
        }
    }

    /// <summary>
    /// Reads the JSON body of a successful response from the Power BI service.
    /// </summary>
    /// <returns>The body, or <see langword="null"/> if the body is the JSON value <c>null</c>.</returns>
    /// <exception cref="BravoException">
    /// The status isn't a success status, the body isn't JSON, or a member has another JSON type than the one that
    /// <typeparamref name="T"/> declares. The error code is <see cref="ErrorCode.ServiceRequestFailed"/>.
    /// </exception>
    public static async Task<T?> ReadPowerBIJsonAsync<T>(this HttpResponseMessage response, CancellationToken cancellationToken)
        where T : class
    {
        var host = response.RequestMessage?.RequestUri?.Host;
        if (!response.IsSuccessStatusCode)
        {
            // The message names only the status, because the body of an error response can repeat text of the
            // request.
            throw new BravoException(
                ErrorCode.ServiceRequestFailed, $"The Power BI service at {host} returned status {(int)response.StatusCode}.");
        }

        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            try
            {
                return await JsonSerializer.DeserializeAsync<T>(stream, s_jsonOptions, cancellationToken).ConfigureAwait(false);
            }
            catch (JsonException exception)
            {
                // Drop the serializer's exception, whose message can quote the text that it couldn't read. The path
                // names only the member, such as "$[3].model.dbName".
                throw new BravoException(
                    ErrorCode.ServiceRequestFailed,
                    $"The Power BI service at {host} returned a response that the application can't read, at {exception.Path ?? "$"}.");
            }
        }
    }
}
