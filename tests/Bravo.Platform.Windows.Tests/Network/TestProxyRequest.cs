namespace Bravo.Platform.Windows.Tests.Network;

/// <summary>
/// A request as a <see cref="TestProxy"/> received it. Only the authentication scheme of its credentials is
/// recorded.
/// </summary>
/// <param name="Method">The HTTP method, <c>CONNECT</c> for a tunnel.</param>
/// <param name="Target">
/// The request target: the absolute URI for a request sent through a proxy, the path for a request sent directly
/// to a server.
/// </param>
/// <param name="AuthorizationScheme">
/// The authentication scheme of the <c>Proxy-Authorization</c> header, if the request has one.
/// </param>
/// <param name="TraceParent">
/// The <c>traceparent</c> header, which identifies the trace of the Activity that sent the request.
/// </param>
internal sealed record TestProxyRequest(string Method, string Target, string? AuthorizationScheme, string? TraceParent = null);
