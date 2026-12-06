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

        var startInfo = new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true };
        Process.Start(startInfo)?.Dispose();
    }
}
