using System;
using System.Collections.Immutable;
using System.Linq;

namespace Bravo.Core.Browser;

/// <summary>
/// The Microsoft Entra ID sign-in sites that a sign-in may open in the default browser.
/// </summary>
/// <remarks>
/// These sites aren't in <see cref="TrustedSites"/>. A link in the web UI must never open a sign-in or consent
/// page, and the text of a model could contain such a link.
/// </remarks>
public static class EntraSignInSites
{
    /// <summary>
    /// The sign-in hosts of the Microsoft clouds:
    /// <see href="https://learn.microsoft.com/entra/identity-platform/authentication-national-cloud#microsoft-entra-authentication-endpoints">Microsoft
    /// Entra authentication endpoints</see>.
    /// </summary>
    private static readonly ImmutableArray<string> s_hosts =
    [
        "login.microsoftonline.com",
        "login.microsoftonline.us",
        "login.partner.microsoftonline.cn",
    ];

    /// <summary>
    /// Returns whether <paramref name="address"/> is an <c>https</c> URL on the host of
    /// <paramref name="authority"/>, the authority that signs the account in, or on a Microsoft cloud sign-in
    /// host.
    /// </summary>
    /// <remarks>
    /// The sign-in library can redirect to the cloud's sign-in host when the authority is an alias of it.
    /// Subdomains and loopback addresses are rejected.
    /// </remarks>
    public static bool Contains(Uri address, Uri authority)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(authority);

        if (!address.IsAbsoluteUri || address.Scheme != Uri.UriSchemeHttps || address.IsLoopback)
        {
            return false;
        }

        var isAuthorityHost = authority.IsAbsoluteUri
            && authority.Scheme == Uri.UriSchemeHttps
            && address.Host.Equals(authority.Host, StringComparison.OrdinalIgnoreCase);

        return isAuthorityHost || s_hosts.Any(host => address.Host.Equals(host, StringComparison.OrdinalIgnoreCase));
    }
}
