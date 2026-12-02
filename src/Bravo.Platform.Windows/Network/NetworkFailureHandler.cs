using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Network;

namespace Bravo.Platform.Windows.Network;

// Timeouts are not handled here. HttpClient enforces its Timeout by cancelling the request, and a handler cannot
// tell that cancellation from one requested by the caller. The component that owns the client can, and reports the
// timeout with NetworkFailure.TimedOut.
/// <summary>
/// Converts the failure of a request that could not reach its server into a <see cref="BravoException"/> with
/// the error code of the cause, for every client that sends through this handler.
/// </summary>
public sealed class NetworkFailureHandler : DelegatingHandler
{
    /// <exception cref="BravoException">
    /// The request could not reach its server. The exception has one of the error codes of
    /// <see cref="NetworkFailure"/>.
    /// </exception>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var destination = GetDestination(request);
        try
        {
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

            return RequireNoProxyChallenge(response, destination);
        }
        catch (HttpRequestException exception) when (NetworkFailure.TryCreate(exception, destination) is { } failure)
        {
            throw failure;
        }
    }

    /// <inheritdoc cref="SendAsync"/>
    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // Overridden as well, so that a client that sends synchronously gets the same errors as with SendAsync.

        var destination = GetDestination(request);
        try
        {
            return RequireNoProxyChallenge(base.Send(request, cancellationToken), destination);
        }
        catch (HttpRequestException exception) when (NetworkFailure.TryCreate(exception, destination) is { } failure)
        {
            throw failure;
        }
    }

    private static Uri GetDestination(HttpRequestMessage request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return request.RequestUri ?? throw new ArgumentException("The request has no address.", nameof(request));
    }

    private static HttpResponseMessage RequireNoProxyChallenge(HttpResponseMessage response, Uri destination)
    {
        // A 407 always comes from a proxy. For an "https" destination .NET throws an HttpRequestException, which
        // NetworkFailure.TryCreate converts. For an "http" destination .NET returns the 407 as a normal response,
        // which is converted to the same error here.
        if (response.StatusCode != HttpStatusCode.ProxyAuthenticationRequired)
        {
            return response;
        }

        response.Dispose();
        throw NetworkFailure.ProxyAuthenticationRequired(destination);
    }
}
