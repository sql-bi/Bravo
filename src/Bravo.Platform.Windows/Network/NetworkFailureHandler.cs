using System;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Network;

namespace Bravo.Platform.Windows.Network;

// The handler doesn't handle timeouts. HttpClient enforces its Timeout by canceling the request, and a handler
// can't tell that cancellation from one that the caller requested. The code that owns the client can, and it
// reports the timeout with NetworkFailure.CreateTimeout.
/// <summary>
/// A message handler that converts the failure of a request that didn't reach its server into a
/// <see cref="BravoException"/> with the error code for the cause.
/// </summary>
public sealed class NetworkFailureHandler : DelegatingHandler
{
    /// <exception cref="BravoException">
    /// The request didn't reach its server. The exception has one of the error codes that
    /// <see cref="NetworkFailure"/> creates.
    /// </exception>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

            return ThrowIfProxyAuthenticationRequired(response, request);
        }
        catch (HttpRequestException exception) when (TryCreateFailure(exception, request, out var failure))
        {
            throw failure;
        }
    }

    // Override the synchronous method too, so that a client that sends synchronously gets the same errors.
    /// <inheritdoc cref="SendAsync"/>
    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            return ThrowIfProxyAuthenticationRequired(base.Send(request, cancellationToken), request);
        }
        catch (HttpRequestException exception) when (TryCreateFailure(exception, request, out var failure))
        {
            throw failure;
        }
    }

    // The destination is the request's URI at the time of the failure. When .NET follows a redirect, it changes
    // that URI to the one that it sends the request to next, so the error names the server that didn't respond.
    // https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/RedirectHandler.cs#L65
    private static bool TryCreateFailure(
        HttpRequestException exception,
        HttpRequestMessage request,
        [NotNullWhen(true)] out BravoException? failure)
    {
        failure = null;

        return request.RequestUri is { } destination && NetworkFailure.TryCreate(exception, destination, out failure);
    }

    private static HttpResponseMessage ThrowIfProxyAuthenticationRequired(
        HttpResponseMessage response,
        HttpRequestMessage request)
    {
        // A 407 always comes from a proxy. For an https destination, .NET throws an HttpRequestException,
        // which NetworkFailure.TryCreate converts. For an http destination, .NET returns the 407 as a normal
        // response, which is converted to the same error here.
        if (response.StatusCode != HttpStatusCode.ProxyAuthenticationRequired || request.RequestUri is not { } destination)
        {
            return response;
        }

        response.Dispose();
        throw NetworkFailure.CreateProxyAuthenticationRequired(destination);
    }
}
