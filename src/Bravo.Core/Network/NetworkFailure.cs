using System;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using Bravo.Core.Errors;

namespace Bravo.Core.Network;

/// <summary>
/// Creates the <see cref="BravoException"/> that tells the web UI why an HTTP request didn't reach its server.
/// </summary>
/// <remarks>
/// Every connection that the application makes reports these causes with the same error codes. The messages
/// name only the destination host, never the rest of the URI or a proxy address.
/// </remarks>
public static partial class NetworkFailure
{
    /// <summary>
    /// Creates the exception for a failed HTTP request, if the cause is one that has an error code.
    /// </summary>
    /// <param name="exception">The exception that the request failed with.</param>
    /// <param name="destination">The URI that the request was sent to.</param>
    /// <param name="failure">
    /// When this method returns <see langword="true"/>, the exception to throw. Its inner exception is
    /// <paramref name="exception"/>, or a copy without the user name and the password of the proxy address if
    /// the message of <paramref name="exception"/> contains them.
    /// </param>
    /// <returns>
    /// <see langword="true"/> if the cause has an error code; otherwise, <see langword="false"/>, and the
    /// caller handles <paramref name="exception"/> itself.
    /// </returns>
    public static bool TryCreate(
        HttpRequestException exception,
        Uri destination,
        [NotNullWhen(true)] out BravoException? failure)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(destination);

        var host = destination.Host;

        failure = exception.HttpRequestError switch
        {
            HttpRequestError.ProxyTunnelError when exception.StatusCode == HttpStatusCode.ProxyAuthenticationRequired
                => CreateProxyAuthenticationRequired(destination, RemoveProxyUserInfo(exception)),
            HttpRequestError.ProxyTunnelError
                => new BravoException(
                    ErrorCode.ProxyConnectionRefused,
                    $"The proxy server refused the connection to {host}.",
                    RemoveProxyUserInfo(exception)),

            // .NET reports an unreachable proxy with the same two errors as an unreachable server, so the
            // message names the server in both cases.
            HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
                => new BravoException(ErrorCode.ServerUnreachable, $"The server {host} can't be reached.", exception),
            HttpRequestError.SecureConnectionError
                => new BravoException(ErrorCode.SecureConnectionFailed, $"A secure connection to {host} couldn't be established.", exception),
            _ => null,
        };

        return failure is not null;
    }

    /// <summary>
    /// Creates the exception for a proxy server that responded with status 407.
    /// </summary>
    /// <param name="destination">The URI that the request was sent to.</param>
    /// <param name="innerException">
    /// The exception that the request failed with, or <see langword="null"/> if the 407 response was returned
    /// to the caller.
    /// </param>
    public static BravoException CreateProxyAuthenticationRequired(Uri destination, Exception? innerException = null)
    {
        ArgumentNullException.ThrowIfNull(destination);

        var message = $"The proxy server requires authentication to connect to {destination.Host}.";

        return new BravoException(ErrorCode.ProxyAuthenticationRequired, message, innerException);
    }

    /// <summary>
    /// Creates the exception for a server that didn't respond within <see cref="HttpClient.Timeout"/>.
    /// </summary>
    /// <remarks>
    /// <see cref="HttpClient"/> enforces its timeout by canceling the request, so the failure isn't an
    /// <see cref="HttpRequestException"/> and <see cref="TryCreate"/> can't handle it. The code that owns the
    /// client calls this method when a request is canceled and the caller didn't cancel it.
    /// </remarks>
    /// <param name="destination">The URI that the request was sent to.</param>
    /// <param name="innerException">The cancellation exception that the client threw.</param>
    public static BravoException CreateTimeout(Uri destination, Exception innerException)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(innerException);

        return new BravoException(ErrorCode.ServerUnreachable, $"The server {destination.Host} didn't respond in time.", innerException);
    }

    // .NET puts the proxy address in the message of the exception for a tunnel that the proxy server refuses,
    // and the application logs the exception. The address of a proxy that an environment variable specifies
    // can have a user name and a password.
    private static HttpRequestException RemoveProxyUserInfo(HttpRequestException exception)
    {
        var message = UserInfoRegex().Replace(exception.Message, string.Empty);

        return message == exception.Message
            ? exception
            : new HttpRequestException(exception.HttpRequestError, message, exception.InnerException, exception.StatusCode);
    }

    // Matches the user name and the password in a URI, with the at sign that follows them.
    [GeneratedRegex(@"(?<=://)[^/\s']*@", RegexOptions.CultureInvariant)]
    private static partial Regex UserInfoRegex();
}
