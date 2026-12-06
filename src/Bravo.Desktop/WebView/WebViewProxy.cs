using System;
using System.Net;
using Bravo.Platform.Windows.Network;

namespace Bravo.Desktop.WebView;

// The class references no WebView2 type, so its tests don't need the WebView2 Runtime.
/// <summary>
/// Applies the application's proxy to WebView2 for the only remote server that the web UI calls, which is the
/// telemetry ingestion endpoint.
/// </summary>
internal sealed class WebViewProxy
{
    // GetCredential always asks for the Basic scheme, whatever scheme the proxy server uses. For Basic,
    // ProxyCredentials returns only the credentials that the user stored, never those of the current Windows
    // user. Chromium, the browser engine of WebView2, already authenticates to a proxy server as the current
    // Windows user for Negotiate and NTLM.
    // https://www.chromium.org/developers/design-documents/http-authentication/
    private const string BasicScheme = "Basic";

    private readonly ApplicationProxy _proxy;
    private readonly ICredentials _credentials;
    private readonly Uri? _remoteAddress;

    /// <param name="proxy">The application's proxy.</param>
    /// <param name="credentials">The credentials for a proxy server that requests authentication.</param>
    /// <param name="remoteAddress">
    /// The only remote server that the web UI calls, or <see langword="null"/> if it calls none.
    /// </param>
    public WebViewProxy(ApplicationProxy proxy, ICredentials credentials, Uri? remoteAddress)
    {
        ArgumentNullException.ThrowIfNull(proxy);
        ArgumentNullException.ThrowIfNull(credentials);

        _proxy = proxy;
        _credentials = credentials;
        _remoteAddress = remoteAddress;
        AdditionalBrowserArguments = GetAdditionalBrowserArguments(proxy, remoteAddress);
    }

    /// <summary>
    /// Gets the browser arguments that configure the proxy in WebView2, or <see langword="null"/> if it needs
    /// none.
    /// </summary>
    public string? AdditionalBrowserArguments { get; }

    /// <summary>
    /// Returns the proxy credentials that the user stored, if the specified server is the proxy server for the
    /// remote server that the web UI calls.
    /// </summary>
    /// <remarks>
    /// Don't call this method on a UI thread. See <see cref="ApplicationProxy.GetProxy(Uri)"/>.
    /// </remarks>
    /// <param name="server">The server that requested authentication from WebView2.</param>
    /// <returns>
    /// The credentials, or <see langword="null"/> for any other server or if the user stored no credentials.
    /// </returns>
    public NetworkCredential? GetCredential(Uri server)
    {
        ArgumentNullException.ThrowIfNull(server);

        if (_remoteAddress is null || _proxy.GetProxy(_remoteAddress) is not { } proxyAddress || !IsSameServer(proxyAddress, server))
        {
            return null;
        }

        return _credentials.GetCredential(proxyAddress, BasicScheme);
    }

    private static string? GetAdditionalBrowserArguments(ApplicationProxy proxy, Uri? remoteAddress)
    {
        // A web UI that calls no remote server needs no proxy, because Chromium never sends loopback requests,
        // such as the web UI's calls to the API, through a proxy.
        // https://chromium.googlesource.com/chromium/src/+/HEAD/net/docs/proxy.md#Implicit-bypass-rules
        // For the system proxy, WebView2 follows the Windows proxy settings by itself.
        if (remoteAddress is null || proxy.IsSystemProxy)
        {
            return null;
        }

        // Microsoft advises against browser arguments in production, because a later WebView2 Runtime can
        // change or remove them. They're used anyway. Without them, WebView2 follows the Windows proxy
        // settings even when the user chose no proxy or a proxy server of their own.
        // https://learn.microsoft.com/microsoft-edge/webview2/concepts/webview-features-flags
        //
        // The proxy is resolved here for the single remote server, and WebView2 gets no bypass list. Chromium
        // bypass rules are wildcard patterns, and the bypass entries in the user settings are regular
        // expressions. Only the scheme, the host, and the port of the proxy server are passed.
        return proxy.GetProxy(remoteAddress) is { } proxyAddress
            ? $"--proxy-server={proxyAddress.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped)}"
            : "--no-proxy-server";
    }

    private static bool IsSameServer(Uri proxyAddress, Uri server)
    {
        return Uri.Compare(
            proxyAddress, server, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
    }
}
