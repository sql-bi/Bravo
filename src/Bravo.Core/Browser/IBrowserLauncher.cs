using System;

namespace Bravo.Core.Browser;

public interface IBrowserLauncher
{
    /// <summary>
    /// Opens <paramref name="address"/>, a URL that <see cref="TrustedSites"/> contains, in the default browser.
    /// </summary>
    void Open(Uri address);

    /// <summary>
    /// Opens <paramref name="address"/>, the Microsoft Entra ID sign-in page that the sign-in library requests,
    /// in the default browser. <see cref="EntraSignInSites"/> must contain the address for
    /// <paramref name="authority"/>, the authority that signs the account in.
    /// </summary>
    /// <remarks>
    /// Only the Power BI sign-in calls this method. No API route opens a sign-in page.
    /// </remarks>
    void OpenSignInPage(Uri address, Uri authority);
}
