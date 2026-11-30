using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Network;

namespace Bravo.Platform.Windows.Network;

/// <summary>
/// Makes a request that does not get the answer of its server fail with the error of its cause, for every
/// client that sends through it.
/// </summary>
public sealed class NetworkFailureHandler : DelegatingHandler
{
    // No code for a time-out here. HttpClient ends a request that takes longer than its Timeout by cancelling
    // it, and a handler cannot tell that cancellation from one of the caller. The component that owns the
    // client can, and reports the time-out with NetworkFailure.TimedOut.

    /// <exception cref="BravoException">
    /// With one of the codes of <see cref="NetworkFailure"/>: the request did not reach its server.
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

    // Overridden like SendAsync: a client that sends synchronously gets the same errors.
    /// <inheritdoc cref="SendAsync"/>
    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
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

    // A 407 always comes from a proxy server. For an "https" destination .NET throws it as an
    // HttpRequestException, which NetworkFailure.TryCreate turns into the error. For an "http" destination .NET
    // returns it as a response, which is turned into the same error here.
    private static HttpResponseMessage RequireNoProxyChallenge(HttpResponseMessage response, Uri destination)
    {
        if (response.StatusCode != HttpStatusCode.ProxyAuthenticationRequired)
        {
            return response;
        }

        response.Dispose();
        throw NetworkFailure.ProxyAuthenticationRequired(destination);
    }
}
