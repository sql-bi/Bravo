using System;

namespace Bravo.Core.Links;

/// <summary>
/// Opens links in the user's browser. This is an interface because tests must not open a browser.
/// </summary>
internal interface IBrowserLauncher
{
    /// <summary>
    /// Opens an address in the user's browser. Returns an error for an address outside <see cref="TrustedSites"/>.
    /// </summary>
    Result Launch(Uri address);
}
