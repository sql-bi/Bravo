using System;
using System.Collections.Immutable;
using System.Linq;

namespace Bravo.Core.Browser;

/// <summary>
/// The websites that the application opens in the default browser: its own site, its documentation, its
/// releases, and the sites that its features link to.
/// </summary>
/// <remarks>
/// A URL on any other site is refused, because it may come from text in a model or in a file that the web UI
/// displays.
/// </remarks>
public static class TrustedSites
{
    /// <summary>
    /// The trusted hosts: each entry matches the host itself and its subdomains, so <c>sqlbi.com</c> also matches
    /// <c>docs.sqlbi.com</c>.
    /// </summary>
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
    /// Returns whether <paramref name="address"/> is an absolute <c>https</c> or <c>http</c> URL whose host is a
    /// trusted site or a subdomain of one.
    /// </summary>
    /// <remarks>
    /// A loopback address is never trusted.
    /// </remarks>
    public static bool Contains(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (!address.IsAbsoluteUri || address.IsLoopback)
        {
            return false;
        }

        if (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp)
        {
            return false;
        }

        return s_hosts.Any(host => IsHostOrBelow(address.Host, host));
    }

    private static bool IsHostOrBelow(string candidate, string host)
    {
        return candidate.Equals(host, StringComparison.OrdinalIgnoreCase)
            || candidate.EndsWith($".{host}", StringComparison.OrdinalIgnoreCase);
    }
}
