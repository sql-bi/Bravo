using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using Bravo.Core.Settings;

namespace Bravo.Platform.Windows.Network;

// .NET fails over to the next proxy only when the handler's proxy is the system proxy object that .NET itself
// creates:
// https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnectionPoolManager.cs#L390
/// <summary>
/// Represents the proxy that the application's HTTP connections use, which the user settings specify: the
/// system proxy, no proxy, or a proxy server that the user configured.
/// </summary>
/// <remarks>
/// The class doesn't implement <see cref="IWebProxy"/>, and for the system proxy it holds no proxy object. A
/// handler without a proxy object uses the system proxy that .NET creates. Only that object fails over to the
/// next proxy when a proxy auto-configuration (PAC) script returns several and one doesn't respond.
/// </remarks>
public sealed class ApplicationProxy
{
    // Pooled connections are closed after this time so that DNS changes are picked up. HttpClient resolves a
    // host name only when it opens a connection.
    // https://learn.microsoft.com/dotnet/fundamentals/networking/http/httpclient-guidelines#dns-behavior
    private static readonly TimeSpan s_pooledConnectionLifetime = TimeSpan.FromMinutes(2);

    private readonly bool _useProxy;

    // The proxy server that the user configured, or null for the system proxy.
    private readonly WebProxy? _proxy;

    private ApplicationProxy(bool useProxy, WebProxy? proxy)
    {
        _useProxy = useProxy;
        _proxy = proxy;
    }

    /// <summary>
    /// Gets a value that indicates whether the application uses the system proxy. .NET reads it from the
    /// <c>HTTP_PROXY</c>, <c>HTTPS_PROXY</c>, <c>ALL_PROXY</c>, and <c>NO_PROXY</c> environment variables or,
    /// if they aren't set, from the user's Windows proxy settings.
    /// </summary>
    public bool IsSystemProxy => _useProxy && _proxy is null;

    /// <summary>
    /// Creates the proxy that the specified settings describe.
    /// </summary>
    public static ApplicationProxy Create(ProxySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        switch (settings.Type)
        {
            case ProxyType.System:
                return new ApplicationProxy(useProxy: true, proxy: null);

            case ProxyType.None:
                return new ApplicationProxy(useProxy: false, proxy: null);

            case ProxyType.Custom:
                if (settings.GetAddressUri() is not { } address)
                {
                    return new ApplicationProxy(useProxy: false, proxy: null);
                }

                // .NET doesn't authenticate with a user name and a password in the address of a WebProxy. It
                // does put the address in the message of the exception for a tunnel that the proxy server
                // refuses, and the application logs that exception. The proxy is therefore created without
                // them.
                var proxy = new WebProxy(
                    RemoveUserInfo(address),
                    settings.BypassOnLocal,
                    settings.GetBypassPatterns().ToArray());

                return new ApplicationProxy(useProxy: true, proxy);

            default:
                throw new ArgumentOutOfRangeException(nameof(settings), settings.Type, "The proxy type is not supported.");
        }
    }

    /// <summary>
    /// Returns the proxy server that a request to the specified destination goes through.
    /// </summary>
    /// <remarks>
    /// Don't call this method on a UI thread. For the system proxy, it can run the PAC script that Windows is
    /// configured with, and it blocks until the script completes.
    /// </remarks>
    /// <returns>
    /// The proxy server address, or <see langword="null"/> if the request goes directly to its server.
    /// </returns>
    public Uri? GetProxy(Uri destination)
    {
        return GetProxy(destination, HttpClient.DefaultProxy);
    }

    /// <summary>
    /// Creates the message handler for the application's HTTP clients. It sends requests through this proxy,
    /// and it converts the failure of a request that didn't reach its server into a
    /// <see cref="Core.Errors.BravoException"/>.
    /// </summary>
    /// <param name="credentials">The credentials for a proxy server that requests authentication.</param>
    public NetworkFailureHandler CreateHandler(ICredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        var handler = new SocketsHttpHandler
        {
            UseProxy = _useProxy,
            Proxy = _proxy,
            DefaultProxyCredentials = credentials,
            PooledConnectionLifetime = s_pooledConnectionLifetime,

            // Don't send a traceparent header. By default, .NET adds it to a request that is sent while an
            // Activity is current, which would give the application's trace ID to the server and to every
            // proxy on the way. The trace ID stays in the log.
            ActivityHeadersPropagator = null,
        };

        return new NetworkFailureHandler { InnerHandler = handler };
    }

    /// <summary>
    /// Makes this proxy the process default proxy and turns off trace context propagation, for the HTTP
    /// clients that the application doesn't create, such as one that a library creates.
    /// </summary>
    /// <remarks>
    /// Call this method before any such client is created. A client reads the default proxy on its first
    /// request and the propagator when it's created, and it keeps both.
    /// </remarks>
    /// <param name="credentials">The credentials for a proxy server that requests authentication.</param>
    public void ApplyToProcess(ICredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        HttpClient.DefaultProxy = CreateDefaultProxy(static () => HttpClient.DefaultProxy, credentials);

        // A client without the application's handler adds a traceparent header for the same reason as in
        // CreateHandler. This propagator writes no header, and it leaves Activity.Current unchanged, so the
        // log records keep their trace IDs.
        // https://learn.microsoft.com/dotnet/api/system.diagnostics.distributedcontextpropagator.createnooutputpropagator
        DistributedContextPropagator.Current = DistributedContextPropagator.CreateNoOutputPropagator();
    }

    // The systemProxy parameter is HttpClient.DefaultProxy as .NET created it. Tests pass a proxy of their own.
    internal Uri? GetProxy(Uri destination, IWebProxy systemProxy)
    {
        ArgumentNullException.ThrowIfNull(destination);

        if (!_useProxy)
        {
            return null;
        }

        // A WebProxy returns the destination itself for a destination that bypasses it. The system proxy
        // returns null.
        var proxy = _proxy ?? systemProxy;
        if (proxy.IsBypassed(destination) || proxy.GetProxy(destination) is not { } proxyUri || proxyUri == destination)
        {
            return null;
        }

        // The address of a proxy that an environment variable specifies can have a user name and a password,
        // which the caller has no use for and could log.
        return RemoveUserInfo(proxyUri);
    }

    // The getSystemProxy parameter returns HttpClient.DefaultProxy as .NET created it. Tests return a proxy of
    // their own. It's called only for the system proxy, because the first read of HttpClient.DefaultProxy
    // creates the system proxy, which reads the Windows proxy settings.
    internal IWebProxy CreateDefaultProxy(Func<IWebProxy> getSystemProxy, ICredentials credentials)
    {
        if (!_useProxy)
        {
            return new WebProxy();
        }

        if (_proxy is null)
        {
            // Keep the system proxy object, because only that object fails over between the proxies of a PAC
            // script. A proxy that an environment variable specifies with a user name and a password already
            // has credentials. They take precedence, but they answer only for that proxy, so the application's
            // credentials answer for any other.
            var systemProxy = getSystemProxy();
            systemProxy.Credentials = systemProxy.Credentials is { } existing
                ? new ChainedCredentials(existing, credentials)
                : credentials;

            return systemProxy;
        }

        return new WebProxy(_proxy.Address, _proxy.BypassProxyOnLocal, _proxy.BypassList) { Credentials = credentials };
    }

    // Returns the address without its user name and password.
    private static Uri RemoveUserInfo(Uri address)
    {
        return address.UserInfo.Length == 0
            ? address
            : new UriBuilder(address) { UserName = string.Empty, Password = string.Empty }.Uri;
    }

    // Returns the first credentials, or the second ones if the first have none for the proxy server.
    private sealed class ChainedCredentials(ICredentials first, ICredentials second) : ICredentials
    {
        private readonly ICredentials _first = first;
        private readonly ICredentials _second = second;

        public NetworkCredential? GetCredential(Uri uri, string authType)
        {
            return _first.GetCredential(uri, authType) ?? _second.GetCredential(uri, authType);
        }
    }
}
