using System;
using System.Collections.Immutable;
using System.Linq;

namespace Bravo.Core.Browser;

/// <summary>
/// Defines the Microsoft Entra ID sign-in pages that a sign-in to the Power BI service opens in the default
/// browser.
/// </summary>
/// <remarks>
/// These sites aren't in <see cref="TrustedSites"/>, so a link in the web UI, which can come from the text in a
/// model, can never open a sign-in or consent page.
/// </remarks>
public static class EntraSignInSites
{
    // The sign-in hosts of the Microsoft clouds, which must match exactly, without subdomains:
    // https://learn.microsoft.com/entra/identity-platform/authentication-national-cloud#microsoft-entra-authentication-endpoints
    // and, for the cloud operated by 21Vianet, https://learn.microsoft.com/graph/deployments.
    private static readonly ImmutableArray<string> s_hosts =
    [
        "login.microsoftonline.com",
        "login.microsoftonline.us",
        "login.partner.microsoftonline.cn",
        "login.chinacloudapi.cn",
    ];

    /// <summary>
    /// Determines whether the specified URL is an absolute <c>https</c> URL on the host of the specified authority
    /// or on the sign-in host of a Microsoft cloud. A loopback address is never a sign-in page.
    /// </summary>
    /// <param name="uri">The URL of the sign-in page.</param>
    /// <param name="authority">
    /// The Microsoft Entra ID authority that signs the account in, as the Power BI service returned it.
    /// </param>
    public static bool Contains(Uri uri, Uri authority)
    {
        ArgumentNullException.ThrowIfNull(uri);
        ArgumentNullException.ThrowIfNull(authority);

        if (!uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps || uri.IsLoopback)
        {
            return false;
        }

        // The sign-in library builds the page from the authority. When the authority is an alias of a cloud's
        // sign-in host, the page can be on that host instead.
        var isAuthorityHost = authority.IsAbsoluteUri
            && authority.Scheme == Uri.UriSchemeHttps
            && uri.Host.Equals(authority.Host, StringComparison.OrdinalIgnoreCase);

        return isAuthorityHost || s_hosts.Any(host => uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase));
    }
}
