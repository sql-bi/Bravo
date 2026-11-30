using System;
using System.Net;
using System.Net.Http;
using Bravo.Core.Errors;

namespace Bravo.Core.Network;

/// <summary>
/// Why a request did not get the answer of its server, as one of the errors that the user interface tells
/// apart. Every connection of the application reports these causes with the same codes.
/// </summary>
public static class NetworkFailure
{
    /// <summary>
    /// The error for an exception of an HTTP request, or <see langword="null"/> when the exception tells none
    /// of the causes: the caller then goes on with the exception. <paramref name="destination"/> is the address
    /// that the request asked for, not the one of a proxy server: the message of the error names its host, and
    /// nothing else of it.
    /// </summary>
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

            // A proxy server that cannot be reached comes here too: .NET reports it with the same two values as a
            // server that cannot be reached. The message then names the server, not the proxy server.
            HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
                => new BravoException(ErrorCode.ServerUnreachable, $"The server {host} cannot be reached.", exception),
            HttpRequestError.SecureConnectionError
                => new BravoException(ErrorCode.SecureConnectionFailed, $"The secure connection to {host} could not be established.", exception),
            _ => null,
        };
    }

    /// <param name="destination">The address that the request asked for, not the one of the proxy server.</param>
    /// <param name="innerException">
    /// What the request failed with, or <see langword="null"/> when the 407 came as a response.
    /// </param>
    public static BravoException ProxyAuthenticationRequired(Uri destination, Exception? innerException = null)
    {
        ArgumentNullException.ThrowIfNull(destination);

        var message = $"The proxy server asks for credentials to reach {destination.Host}.";

        return new BravoException(ErrorCode.ProxyAuthenticationRequired, message, innerException);
    }

    /// <summary>
    /// The error of a server that did not answer within <see cref="HttpClient.Timeout"/>. The component that
    /// owns the client throws it, when a request is cancelled and the caller did not cancel it:
    /// <see cref="TryCreate"/> never sees that time-out, which is no <see cref="HttpRequestException"/>.
    /// <paramref name="innerException"/> is the cancellation that the client ended the request with.
    /// </summary>
    public static BravoException TimedOut(Uri destination, Exception innerException)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(innerException);

        return new BravoException(ErrorCode.ServerUnreachable, $"The server {destination.Host} did not answer in time.", innerException);
    }
}
