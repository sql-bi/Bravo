using System;
using System.Net;
using Bravo.Platform.Windows.Network;

namespace Bravo.Desktop.WebView;

// The class depends on no WebView2 type.
/// <summary>
/// Applies the proxy configured in the user settings to WebView2, for the only remote server that the web UI
/// calls: the telemetry ingestion endpoint.
/// </summary>
internal sealed class WebViewProxy
{
    // GetCredential always asks for the "Basic" scheme, whatever scheme the proxy uses. For Basic,
    // ProxyCredentials returns only the credentials that the user stored, never those of the current Windows
    // user. Chromium, the browser engine of WebView2, already authenticates to a proxy as the current Windows
    // user by itself, for Negotiate and NTLM:
    // https://www.chromium.org/developers/design-documents/http-authentication/
    private const string BasicScheme = "Basic";

    private readonly ProxySelection _selection;
    private readonly ICredentials _credentials;
    private readonly Uri? _remoteAddress;

    /// <param name="selection">The proxy configured in the user settings, read when the host started.</param>
    /// <param name="credentials">The source of the credentials for proxy authentication.</param>
    /// <param name="remoteAddress">
    /// The only remote server that the web UI calls, or <see langword="null"/> if it calls none.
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
    /// The browser arguments that configure the proxy of WebView2, or <see langword="null"/> if it needs none.
    /// </summary>
    public string? BrowserArguments { get; }

    /// <summary>
    /// Returns the proxy credentials that the user stored if <paramref name="server"/>, the server that
    /// requested authentication from WebView2, is the proxy used to reach the remote server of the web UI.
    /// </summary>
    /// <remarks>
    /// Do not call it on a UI thread, for the reason given in <see cref="ProxySelection.GetProxy(Uri)"/>.
    /// </remarks>
    /// <returns>
    /// The credentials, or <see langword="null"/> for any other server, and if the user stored no credentials.
    /// </returns>
    public NetworkCredential? GetCredential(Uri server)
    {
        ArgumentNullException.ThrowIfNull(server);

        if (_remoteAddress is null || _selection.GetProxy(_remoteAddress) is not { } proxy || !IsSameServer(proxy, server))
        {
            return null;
        }

        return _credentials.GetCredential(proxy, BasicScheme);
    }

    private static string? GetBrowserArguments(ProxySelection selection, Uri? remoteAddress)
    {
        // No arguments in two cases. A web UI that calls no remote server needs no proxy: by default Chromium
        // does not send loopback requests, such as the calls of the web UI to the host, through a proxy.
        // https://chromium.googlesource.com/chromium/src/+/HEAD/net/docs/proxy.md#Implicit-bypass-rules
        // With the System setting, WebView2 follows the Windows proxy settings by itself.
        if (remoteAddress is null || selection.FollowsSystem)
        {
            return null;
        }

        // Microsoft advises against browser arguments in production, because a later WebView2 Runtime may change or
        // remove them: https://learn.microsoft.com/microsoft-edge/webview2/concepts/webview-features-flags
        // They are used here anyway. Without them WebView2 follows the Windows proxy settings, even when the user
        // chose None or Custom.
        //
        // The proxy is resolved here, for the single remote server, instead of passing a bypass list to WebView2:
        // Chromium bypass rules are not regular expressions, and the bypass entries of the user settings are.
        // If those entries exclude the remote server, WebView2 gets "--no-proxy-server". Only the scheme, the
        // host and the port of the proxy are passed, never a user name or a password.
        return selection.GetProxy(remoteAddress) is { } proxy
            ? $"--proxy-server={proxy.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped)}"
            : "--no-proxy-server";
    }

    private static bool IsSameServer(Uri proxy, Uri server)
    {
        return Uri.Compare(proxy, server, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
    }
}
