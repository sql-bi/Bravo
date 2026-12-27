using System;
using System.ComponentModel;
using System.Diagnostics;

namespace Bravo.Core.Links;

internal sealed class BrowserLauncher : IBrowserLauncher
{
    public Result Launch(Uri address)
    {
        if (!TrustedSites.Contains(address))
        {
            return LinkErrors.UntrustedSite;
        }

        var startInfo = new ProcessStartInfo(address.AbsoluteUri)
        {
            UseShellExecute = true,
        };

        try
        {
            Process.Start(startInfo)?.Dispose();

            return Result.Success;
        }
        catch (Win32Exception exception)
        {
            return LinkErrors.OpenFailed(exception);
        }
    }
}
