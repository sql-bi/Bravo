using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Network;
using Bravo.Core.PowerBI.Service;

namespace Bravo.Platform.Windows.PowerBI.Service;

/// <summary>
/// Builds, sends, and reads HTTP requests to the Power BI service, with the errors common to all of them.
/// </summary>
internal static class ServiceRequest
{
    /// <summary>
    /// Creates a request to <paramref name="address"/> with <paramref name="accessToken"/>, if any, as its bearer
    /// token.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.ServiceRequestFailed"/>: <paramref name="address"/> isn't an <c>https</c> address.
    /// </exception>
    public static HttpRequestMessage Create(HttpMethod method, Uri address, ServiceAccessToken? accessToken = null)
    {
        // The address can come from a service response, such as a cluster address. Whatever its source, an
        // access token is never sent without TLS.
        if (address.Scheme != Uri.UriSchemeHttps)
        {
            throw new BravoException(
                ErrorCode.ServiceRequestFailed,
                $"The Power BI service address at {address.Host} is not an https address.");
        }

        var request = new HttpRequestMessage(method, address);
        if (accessToken is not null)
        {
            // Set the token on this request only, never as a default header of the client, which other requests
            // share.
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken.Value);
        }

        return request;
    }

    /// <summary>
    /// Sends <paramref name="request"/> and returns the response, whatever its status.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.ServiceRequestFailed"/>: the request failed for a reason that
    /// <see cref="NetworkFailure"/> doesn't identify.
    /// A <see cref="NetworkFailure"/> error code: the request didn't reach the service, or the service didn't
    /// respond within the timeout of <paramref name="client"/>.
    /// </exception>
    public static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var address = request.RequestUri ?? throw new ArgumentException("The request has no address.", nameof(request));
        try
        {
            return await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new BravoException(
                ErrorCode.ServiceRequestFailed, $"The request to the Power BI service at {address.Host} failed.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The caller didn't cancel, so HttpClient.Timeout elapsed. The client's handler can't report that.
            throw NetworkFailure.TimedOut(address, exception);
        }
    }

    /// <summary>
    /// Reads the body of a successful response as JSON.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.ServiceRequestFailed"/>: the status isn't a success status, or the body isn't JSON.
    /// </exception>
    public static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
        {
            // The message contains only the status. The body of an error response can echo request text.
            throw new BravoException(
                ErrorCode.ServiceRequestFailed,
                $"The Power BI service at {response.RequestMessage?.RequestUri?.Host} returned status {(int)response.StatusCode}.");
        }

        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            try
            {
                return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            catch (JsonException)
            {
                // Drop the parser's exception: its message quotes the text that it couldn't read.
                throw new BravoException(ErrorCode.ServiceRequestFailed, "The Power BI service returned a response that is not JSON.");
            }
        }
    }

    /// <summary>
    /// Returns the <paramref name="name"/> property of <paramref name="item"/> if it's a string; otherwise,
    /// <see langword="null"/>.
    /// </summary>
    public static string? GetString(JsonElement item, string name)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    /// <summary>
    /// Returns <paramref name="text"/> as a URI if it's an absolute <c>https</c> URL; otherwise,
    /// <see langword="null"/>.
    /// </summary>
    public static Uri? ParseHttpsUri(string? text)
    {
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;
    }
}
