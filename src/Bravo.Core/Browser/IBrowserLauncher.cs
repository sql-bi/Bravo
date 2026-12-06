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
}
