using System;

namespace Bravo.Desktop.WebView;

/// <summary>
/// The URLs of the web UI in WebView2: the virtual host name that WebView2 maps to the content folder, the
/// origin of the web UI, and the URL of its start page.
/// </summary>
internal static class PageAddress
{
    // WebView2 serves the web UI itself, with a virtual host name mapping; the HTTP server of the host does not
    // serve it. The origin of the web UI is therefore the same at every start, and what the web UI keeps in
    // localStorage survives a restart. Served by the API, the web UI would have the origin
    // http://127.0.0.1:<port>, and Windows assigns that port at every start.
    // ".invalid" is a top-level domain that RFC 6761 reserves: no real site has a name under it.
    // https://www.rfc-editor.org/rfc/rfc6761.html#section-6.4
    public const string HostName = "bravo.invalid";

    public const string Origin = "https://" + HostName;

    public const string IndexFileName = "index.html";

    public const string Start = Origin + "/" + IndexFileName;

    /// <summary>
    /// Returns whether <paramref name="address"/> is an absolute URL whose origin is <see cref="Origin"/>.
    /// </summary>
    public static bool Contains(string? address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
        {
            return false;
        }

        return uri.Scheme == Uri.UriSchemeHttps
            && uri.IsDefaultPort
            && string.Equals(uri.IdnHost, HostName, StringComparison.OrdinalIgnoreCase);
    }
}
