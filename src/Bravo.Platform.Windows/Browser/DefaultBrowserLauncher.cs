using System;
using System.Diagnostics;
using Bravo.Core.Browser;

namespace Bravo.Platform.Windows.Browser;

/// <summary>
/// Opens a URL in the default browser: the program that Windows associates with the <c>https</c> and
/// <c>http</c> URL schemes.
/// </summary>
public sealed class DefaultBrowserLauncher : IBrowserLauncher
{
    public void Open(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);

        // With UseShellExecute, Process.Start runs whatever the string names: a program or a document as well as
        // a URL. The address is therefore checked here too, although POST /browser/open has already validated
        // its request: other code calls this class directly. The shell gets Uri.AbsoluteUri, the canonical,
        // percent-encoded form of the URL.
        if (!TrustedSites.Contains(address))
        {
            throw new ArgumentException("The address is not the one of a page on a trusted site.", nameof(address));
        }

        var startInfo = new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true };
        Process.Start(startInfo)?.Dispose();
    }
}
