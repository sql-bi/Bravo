using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using Bravo.Core.Settings;

namespace Bravo.Platform.Windows.Network;

/// <summary>
/// The proxy that the proxy settings of the user ask for, as the connections use it: the one of the system,
/// none, or the server that the user named.
/// </summary>
public sealed class ProxySelection
{
    // A connection is replaced after this time, so that a change of the DNS record of its server is seen: the
    // name is resolved only when a connection is made.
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
            // No proxy object here, and none that wraps HttpClient.DefaultProxy: the handler then uses the system
            // proxy object of .NET itself. Only for that object .NET goes on to the next proxy when a script
            // names several and one does not answer:
            // https://github.com/dotnet/runtime/blob/9adc3b093f764b104046918bfabc06319a3200f6/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpConnectionPoolManager.cs#L390
            // That object reads the environment variables HTTP_PROXY, HTTPS_PROXY, ALL_PROXY and NO_PROXY and,
            // only when none of them names a proxy, the proxy settings of the Windows user:
            // https://learn.microsoft.com/dotnet/api/system.net.http.httpclient.defaultproxy
            ProxyType.System => new ProxySelection(useProxy: true, proxy: null),
            ProxyType.None => new ProxySelection(useProxy: false, proxy: null),
            ProxyType.Custom => ForServer(settings),
            _ => throw new ArgumentOutOfRangeException(nameof(settings), settings.Type, "No proxy for the type."),
        };
    }

    public bool FollowsSystem => _useProxy && _proxy is null;

    /// <summary>
    /// The proxy server that a request to an address goes through, or <see langword="null"/> when the request
    /// goes straight to its server. Never call it on the thread of a window: with the proxy of the system it
    /// may run the auto-configuration script of Windows, and it returns only when the script has ended.
    /// </summary>
    public Uri? GetProxy(Uri destination)
    {
        return GetProxy(destination, HttpClient.DefaultProxy);
    }

    // For the tests: they give a proxy of their own as systemProxy, in place of HttpClient.DefaultProxy, which
    // is the proxy of the machine that runs them.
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

    /// <param name="credentials">What answers a proxy server that asks for credentials.</param>
    public NetworkFailureHandler CreateHandler(ICredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        var handler = new SocketsHttpHandler
        {
            UseProxy = _useProxy,
            Proxy = _proxy,
            DefaultProxyCredentials = credentials,
            PooledConnectionLifetime = s_connectionLifetime,

            // No traceparent header. By default .NET adds it to a request that is sent while an Activity is
            // current, and the server would read in it the trace id of the host: the trace stays in the log.
            ActivityHeadersPropagator = null,
        };

        return new NetworkFailureHandler { InnerHandler = handler };
    }

    /// <summary>
    /// Gives the proxy to the HTTP clients that the host does not create, such as the one of a library: such a
    /// client takes the default proxy of the process at its first request, and keeps it.
    /// </summary>
    /// <param name="credentials">What answers a proxy server that asks for credentials.</param>
    public void ApplyToProcess(ICredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);

        HttpClient.DefaultProxy = ForProcess(HttpClient.DefaultProxy, credentials);
    }

    // systemProxy is HttpClient.DefaultProxy as .NET made it; a test gives a proxy of its own.
    internal IWebProxy ForProcess(IWebProxy systemProxy, ICredentials credentials)
    {
        if (!_useProxy)
        {
            return new WebProxy();
        }

        if (_proxy is null)
        {
            // The system proxy object of .NET stays the default proxy, for the reason given in For: only for it
            // .NET goes on to the next proxy of a script. "??=" and not "=": a proxy that an environment
            // variable names with a user name and a password has its credentials already, and keeps them.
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

        // The address is taken with any scheme. For a scheme that .NET supports for no proxy, every request then
        // throws a NotSupportedException, which NetworkFailureHandler does not turn into an error with a code.
        var proxy = new WebProxy(address, settings.BypassOnLocal, settings.GetBypassPatterns().ToArray());

        return new ProxySelection(useProxy: true, proxy);
    }
}
