using System;
using System.Net;
using Bravo.Platform.Windows.Network;

namespace Bravo.Desktop.WebView;

/// <summary>
/// How the page reaches the one server outside the machine that it calls, the endpoint of its telemetry: through
/// the proxy of the settings, as every connection of the host. It knows no type of the engine.
/// </summary>
internal sealed class WebViewProxy
{
    // The credentials are asked for as for Basic, whatever the scheme of the proxy server: for Basic
    // ProxyCredentials gives the credentials that the user entered, and never the Windows user. The engine
    // answers a proxy server as the Windows user by itself, when the server asks with Negotiate or NTLM:
    // https://www.chromium.org/developers/design-documents/http-authentication/
    private const string BasicScheme = "Basic";

    private readonly ProxySelection _selection;
    private readonly ICredentials _credentials;
    private readonly Uri? _remoteAddress;

    /// <param name="selection">The proxy of the settings, read when the host started.</param>
    /// <param name="credentials">What answers a proxy server that asks for credentials.</param>
    /// <param name="remoteAddress">
    /// The one server outside the machine that the page calls, or <see langword="null"/> when it calls none.
    /// </param>
    public WebViewProxy(ProxySelection selection, ICredentials credentials, Uri? remoteAddress)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(credentials);

        _selection = selection;
        _credentials = credentials;
        _remoteAddress = remoteAddress;
        BrowserArguments = GetBrowserArguments(selection, remoteAddress);
    }

    /// <summary>
    /// The browser arguments that give the engine the proxy of the settings, or <see langword="null"/> when it
    /// needs none.
    /// </summary>
    public string? BrowserArguments { get; }

    /// <summary>
    /// The credentials that the user entered, when <paramref name="server"/>, the server that asked the webview
    /// for credentials, is the proxy server on the way to the one server that the page calls.
    /// <see langword="null"/> for any other server, and when the user entered none. Never call it on the thread
    /// of a window: <see cref="ProxySelection.GetProxy(Uri)"/> says why.
    /// </summary>
    public NetworkCredential? GetCredential(Uri server)
    {
        ArgumentNullException.ThrowIfNull(server);

        if (_remoteAddress is null || _selection.GetProxy(_remoteAddress) is not { } proxy || !IsSameServer(proxy, server))
        {
            return null;
        }

        return _credentials.GetCredential(proxy, BasicScheme);
    }

    // The engine gets the proxy as browser arguments, though Microsoft tells production applications not to use
    // them, because a later engine may change or remove one:
    // https://learn.microsoft.com/microsoft-edge/webview2/concepts/webview-features-flags
    // Without them the engine follows the proxy settings of Windows, also when the user chose None or Custom.
    private static string? GetBrowserArguments(ProxySelection selection, Uri? remoteAddress)
    {
        // No argument in two cases. A page that calls no server outside the machine needs no proxy: the engine
        // sends no request for the loopback address, where the page calls the host, to a proxy.
        // https://chromium.googlesource.com/chromium/src/+/HEAD/net/docs/proxy.md#Implicit-bypass-rules
        // With the proxy of the system the engine follows the proxy settings of Windows by itself.
        if (remoteAddress is null || selection.FollowsSystem)
        {
            return null;
        }

        // The proxy is computed here for the one server that the page calls, and the engine gets no bypass
        // list: the list of the engine takes no regular expressions, which the entries of the settings are.
        // When those entries leave that server out of the proxy, the engine gets no proxy at all. The proxy
        // server is given as its scheme, host and port alone: never a user name or a password.
        return selection.GetProxy(remoteAddress) is { } proxy
            ? $"--proxy-server={proxy.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped)}"
            : "--no-proxy-server";
    }

    private static bool IsSameServer(Uri proxy, Uri server)
    {
        return Uri.Compare(proxy, server, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
    }
}
