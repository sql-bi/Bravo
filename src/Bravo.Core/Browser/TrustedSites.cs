using System;
using System.Collections.Immutable;
using System.Linq;

namespace Bravo.Core.Browser;

/// <summary>
/// Defines the websites that the application opens in the default browser: its own site, its documentation, its
/// releases, and the sites that its features link to.
/// </summary>
/// <remarks>
/// A URL on any other site is rejected, because a link can come from the text in a model or in a file that the
/// web UI displays.
/// </remarks>
public static class TrustedSites
{
    // Each entry matches the host itself and its subdomains, so sqlbi.com also matches docs.sqlbi.com.
    private static readonly ImmutableArray<string> s_hosts =
    [
        "bravo.bi",
        "sqlbi.com",
        "github.com",
        "microsoft.com",
        "daxformatter.com",
        "bravorelease.blob.core.windows.net",
        "code.visualstudio.com",
        "marketplace.visualstudio.com",
    ];

    /// <summary>
    /// Determines whether the specified URL is an absolute <c>https</c> or <c>http</c> URL whose host is a
    /// trusted site or a subdomain of one. A loopback address is never trusted.
    /// </summary>
    public static bool Contains(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);

        if (!uri.IsAbsoluteUri || uri.IsLoopback)
        {
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
        {
            return false;
        }

        return s_hosts.Any(host => IsHostOrSubdomain(uri.Host, host));
    }

    private static bool IsHostOrSubdomain(string candidate, string host)
    {
        return candidate.Equals(host, StringComparison.OrdinalIgnoreCase)
            || candidate.EndsWith($".{host}", StringComparison.OrdinalIgnoreCase);
    }
}
