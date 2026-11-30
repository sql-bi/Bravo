using System;

namespace Bravo.Core.Browser;

public interface IBrowserLauncher
{
    /// <summary>
    /// Opens <paramref name="address"/>, a URL that <see cref="TrustedSites"/> contains, in the default browser.
    /// </summary>
    void Open(Uri address);
}
