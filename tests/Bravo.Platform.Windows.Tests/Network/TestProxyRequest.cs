namespace Bravo.Platform.Windows.Tests.Network;

/// <summary>
/// A request that a <see cref="TestProxy"/> received.
/// </summary>
/// <param name="Method">The HTTP method, which is <c>CONNECT</c> for a tunnel.</param>
/// <param name="Target">
/// The request target. It's the absolute URI for a request sent through a proxy, and the path for a request
/// sent directly to a server.
/// </param>
/// <param name="AuthorizationScheme">
/// The authentication scheme of the <c>Proxy-Authorization</c> header, if the request has one. The credentials
/// themselves aren't recorded.
/// </param>
/// <param name="TraceParent">The <c>traceparent</c> header, if the request has one.</param>
/// <param name="HasAcceptedCredentials">
/// Whether the <c>Proxy-Authorization</c> header has the credentials in <see cref="TestProxy.Accepts"/>.
/// </param>
internal sealed record TestProxyRequest(
    string Method,
    string Target,
    string? AuthorizationScheme,
    string? TraceParent = null,
    bool HasAcceptedCredentials = false);
