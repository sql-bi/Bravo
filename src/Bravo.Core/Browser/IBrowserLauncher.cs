using System;
using System.ComponentModel;

namespace Bravo.Core.Browser;

/// <summary>
/// Opens web pages in the user's default browser.
/// </summary>
public interface IBrowserLauncher
{
    /// <summary>
    /// Opens the specified URL in the default browser.
    /// </summary>
    /// <param name="uri">A URL that <see cref="TrustedSites"/> contains.</param>
    /// <exception cref="ArgumentException"><paramref name="uri"/> isn't on a trusted site.</exception>
    /// <exception cref="Win32Exception">The operating system couldn't open the URL.</exception>
    void Open(Uri uri);

    /// <summary>
    /// Opens the specified Microsoft Entra ID sign-in page in the default browser.
    /// </summary>
    /// <remarks>
    /// Only the sign-in to the Power BI service calls this method. No API route opens a sign-in page.
    /// </remarks>
    /// <param name="uri">A URL that <see cref="EntraSignInSites"/> contains for <paramref name="authority"/>.</param>
    /// <param name="authority">The Microsoft Entra ID authority that signs the account in.</param>
    /// <exception cref="ArgumentException"><paramref name="uri"/> isn't a sign-in page.</exception>
    /// <exception cref="Win32Exception">The operating system couldn't open the URL.</exception>
    void OpenSignInPage(Uri uri, Uri authority);
}
