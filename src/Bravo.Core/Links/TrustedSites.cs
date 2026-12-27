using System;
using System.Linq;

namespace Bravo.Core.Links;

/// <summary>
/// Represents the sites that Bravo opens in the user's browser. The page also shows text that comes from models, so it
/// can't be trusted to open any address.
/// </summary>
internal static class TrustedSites
{
    private static readonly string[] s_hosts =
    [
        "bravo.bi",
        "bravorelease.blob.core.windows.net",
        "code.visualstudio.com",
        "daxformatter.com",
        "github.com",
        "marketplace.visualstudio.com",
        "microsoft.com",
        "sqlbi.com",
    ];

    /// <summary>
    /// Determines whether an address belongs to one of the sites or to one of their subdomains.
    /// </summary>
    public static bool Contains(Uri address)
    {
        var isWebAddress = address.IsAbsoluteUri
            && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);

        return isWebAddress && s_hosts.Any(IsHostOfAddress);

        bool IsHostOfAddress(string host)
        {
            return address.Host == host || address.Host.EndsWith($".{host}", StringComparison.Ordinal);
        }
    }
}
