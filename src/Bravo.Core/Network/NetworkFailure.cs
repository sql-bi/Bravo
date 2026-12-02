using System;
using System.Net;
using System.Net.Http;
using Bravo.Core.Errors;

namespace Bravo.Core.Network;

/// <summary>
/// Maps a failed HTTP request to the error that tells the user interface why the server could not be reached.
/// </summary>
/// <remarks>
/// All connections of the application report these causes with the same error codes.
/// </remarks>
public static class NetworkFailure
{
    /// <summary>
    /// Returns the error for a failed HTTP request, or <see langword="null"/> if the exception matches none of
    /// the known causes: the caller then handles the exception itself.
    /// </summary>
    /// <remarks>
    /// <paramref name="destination"/> is the URI that the request was sent to, not the address of a proxy. The
    /// error message contains only its host name.
    /// </remarks>
    public static BravoException? TryCreate(HttpRequestException exception, Uri destination)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(destination);

        var host = destination.Host;

        return exception.HttpRequestError switch
        {
            HttpRequestError.ProxyTunnelError when exception.StatusCode == HttpStatusCode.ProxyAuthenticationRequired
                => ProxyAuthenticationRequired(destination, exception),
            HttpRequestError.ProxyTunnelError
                => new BravoException(ErrorCode.ProxyConnectionRefused, $"The proxy server refused the connection to {host}.", exception),

            // An unreachable proxy also ends up here: .NET reports it with the same two values as an unreachable
            // server. The message then names the server, not the proxy.
            HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
                => new BravoException(ErrorCode.ServerUnreachable, $"The server {host} cannot be reached.", exception),
            HttpRequestError.SecureConnectionError
                => new BravoException(ErrorCode.SecureConnectionFailed, $"The secure connection to {host} could not be established.", exception),
            _ => null,
        };
    }

    /// <param name="destination">The URI that the request was sent to, not the address of the proxy.</param>
    /// <param name="innerException">
    /// The exception that the request failed with, or <see langword="null"/> if the 407 arrived as a response.
    /// </param>
    public static BravoException ProxyAuthenticationRequired(Uri destination, Exception? innerException = null)
    {
        ArgumentNullException.ThrowIfNull(destination);

        var message = $"The proxy server asks for credentials to reach {destination.Host}.";

        return new BravoException(ErrorCode.ProxyAuthenticationRequired, message, innerException);
    }

    /// <summary>
    /// Returns the error for a server that did not respond within <see cref="HttpClient.Timeout"/>.
    /// </summary>
    /// <remarks>
    /// The component that owns the client throws it when a request is cancelled but the caller did not cancel it.
    /// <see cref="TryCreate"/> cannot handle that timeout, because it is not an
    /// <see cref="HttpRequestException"/>. <paramref name="innerException"/> is the cancellation exception that
    /// the client threw.
    /// </remarks>
    public static BravoException TimedOut(Uri destination, Exception innerException)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(innerException);

        return new BravoException(ErrorCode.ServerUnreachable, $"The server {destination.Host} did not answer in time.", innerException);
    }
}
