using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using Bravo.Core.Settings;

namespace Bravo.Platform.Windows.Network;

/// <summary>
/// The proxy that HTTP connections use, as configured in the user settings: the system proxy, no proxy, or
/// the proxy server that the user specified.
/// </summary>
public sealed class ProxySelection
{
    // Pooled connections are recycled after this time, so that DNS changes are picked up: HttpClient resolves a
    // host name only when it opens a connection.
    // https://learn.microsoft.com/dotnet/fundamentals/networking/http/httpclient-guidelines#dns-behavior
    private static readonly TimeSpan s_connectionLifetime = TimeSpan.FromMinutes(2);

    private readonly bool _useProxy;
    private readonly WebProxy? _proxy;

    private ProxySelection(bool useProxy, WebProxy? proxy)
    {
        _useProxy = useProxy;
        _proxy = proxy;
    }

    public static ProxySelection For(ProxySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return settings.Type switch
        {
            // Deliberately no IWebProxy of our own here, not even a wrapper around HttpClient.DefaultProxy: the
            // handler then uses the built-in system proxy of .NET. Only with that object does .NET fail over to
            // the next proxy when a PAC script returns several and one does not respond:
            // https://github.com/dotnet/runtime/blob/9adc3b093f764b104046918bfabc06319a3200f6/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnectionPoolManager.cs#L390
            // The system proxy is configured from the environment variables HTTP_PROXY, HTTPS_PROXY, ALL_PROXY
            // and NO_PROXY or, if they are not set, from the Windows proxy settings of the user:
            // https://learn.microsoft.com/dotnet/api/system.net.http.httpclient.defaultproxy
            ProxyType.System => new ProxySelection(useProxy: true, proxy: null),
            ProxyType.None => new ProxySelection(useProxy: false, proxy: null),
            ProxyType.Custom => ForServer(settings),
            _ => throw new ArgumentOutOfRangeException(nameof(settings), settings.Type, "No proxy for the type."),
        };
    }

    public bool FollowsSystem => _useProxy && _proxy is null;

    /// <summary>
    /// Returns the proxy that a request to <paramref name="destination"/> goes through, or
    /// <see langword="null"/> if the request goes directly to its server.
    /// </summary>
    /// <remarks>
    /// Do not call it on a UI thread: with the system proxy it may run the PAC script configured in Windows, and
    /// it blocks until the script completes.
    /// </remarks>
    public Uri? GetProxy(Uri destination)
    {
        return GetProxy(destination, HttpClient.DefaultProxy);
    }

    // For tests: they pass their own proxy as systemProxy instead of HttpClient.DefaultProxy, which is the proxy
    // of the machine they run on.
    internal Uri? GetProxy(Uri destination, IWebProxy systemProxy)
    {
        ArgumentNullException.ThrowIfNull(destination);

        if (!_useProxy)
        {
            return null;
        }

        var proxy = _proxy ?? systemProxy;

        return proxy.IsBypassed(destination) || proxy.GetProxy(destination) is not { } server || server == destination
            ? null
            : server;
    }

    /// <param name="credentials">The source of the credentials for proxy authentication.</param>
    public NetworkFailureHandler CreateHandler(ICredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        var handler = new SocketsHttpHandler
        {
            UseProxy = _useProxy,
            Proxy = _proxy,
            DefaultProxyCredentials = credentials,
            PooledConnectionLifetime = s_connectionLifetime,

            // Do not send a traceparent header. By default .NET adds it to requests that are sent while an
            // Activity is current, which would disclose the trace ID of the host to the server. The trace stays
            // in the log.
            ActivityHeadersPropagator = null,
        };

        return new NetworkFailureHandler { InnerHandler = handler };
    }

    /// <summary>
    /// Sets the proxy as the default proxy of the process, and stops the process from sending the trace of an
    /// <see cref="Activity"/> in its requests, for the HTTP clients that the host does not create, such as those
    /// of a library.
    /// </summary>
    /// <remarks>
    /// Call it before such a client is created: a client takes the default proxy on its first request, and
    /// whether it sends the trace when it is created, and keeps both.
    /// </remarks>
    /// <param name="credentials">The source of the credentials for proxy authentication.</param>
    public void ApplyToProcess(ICredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        HttpClient.DefaultProxy = ForProcess(HttpClient.DefaultProxy, credentials);

        // The same rule as in CreateHandler, for a client that has no handler of the host: by default it adds a
        // traceparent header to a request that is sent while an Activity is current, which would disclose the
        // trace ID of the host to the server and to every proxy on the way. This propagator writes no header
        // (https://learn.microsoft.com/dotnet/api/system.diagnostics.distributedcontextpropagator.createnooutputpropagator).
        // Activity.Current is not changed: the trace stays in the log.
        DistributedContextPropagator.Current = DistributedContextPropagator.CreateNoOutputPropagator();
    }

    // systemProxy is HttpClient.DefaultProxy as .NET created it. Tests pass their own proxy.
    internal IWebProxy ForProcess(IWebProxy systemProxy, ICredentials credentials)
    {
        if (!_useProxy)
        {
            return new WebProxy();
        }

        if (_proxy is null)
        {
            // Keep the built-in system proxy of .NET as the default proxy, for the reason given in For: only with
            // that object does .NET fail over between the proxies of a PAC script. "??=" instead of "=": a proxy
            // that an environment variable specifies with a user name and a password already has its
            // credentials, and they must be kept.
            systemProxy.Credentials ??= credentials;
            return systemProxy;
        }

        return new WebProxy(_proxy.Address, _proxy.BypassProxyOnLocal, _proxy.BypassList) { Credentials = credentials };
    }

    private static ProxySelection ForServer(ProxySettings settings)
    {
        if (settings.GetServerAddress() is not { } address)
        {
            return new ProxySelection(useProxy: false, proxy: null);
        }

        // The address is accepted with any scheme. If .NET does not support the scheme for a proxy, every
        // request throws a NotSupportedException, which NetworkFailureHandler does not convert to an error code.
        var proxy = new WebProxy(address, settings.BypassOnLocal, settings.GetBypassPatterns().ToArray());

        return new ProxySelection(useProxy: true, proxy);
    }
}
