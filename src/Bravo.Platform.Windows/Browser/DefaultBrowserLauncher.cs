using System;
using System.Diagnostics;
using Bravo.Core.Browser;

namespace Bravo.Platform.Windows.Browser;

/// <summary>
/// Opens a URL in the default browser, which is the program that Windows associates with the <c>https</c> and
/// <c>http</c> URL schemes.
/// </summary>
public sealed class DefaultBrowserLauncher : IBrowserLauncher
{
    public void Open(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);

        // With UseShellExecute, Process.Start opens whatever the string specifies, which can be a program or a
        // document as well as a URL. Check the URL here, whatever the caller has already checked, and pass the
        // shell the canonical, percent-encoded form.
        if (!TrustedSites.Contains(uri))
        {
            throw new ArgumentException("The URL isn't on a trusted site.", nameof(uri));
        }

        Start(uri);
    }

    public void OpenSignInPage(Uri uri, Uri authority)
    {
        ArgumentNullException.ThrowIfNull(uri);
        ArgumentNullException.ThrowIfNull(authority);

        // The sign-in library builds the URL from the authority that the Power BI service returned. Check it
        // anyway, for the reason given in Open.
        if (!EntraSignInSites.Contains(uri, authority))
        {
            throw new ArgumentException("The URL isn't a Microsoft Entra ID sign-in page.", nameof(uri));
        }

        Start(uri);
    }

    private static void Start(Uri uri)
    {
        var startInfo = new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true };
        Process.Start(startInfo)?.Dispose();
    }
}
