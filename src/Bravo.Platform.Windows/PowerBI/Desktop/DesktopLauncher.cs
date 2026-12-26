using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Windows.Win32;
using Windows.Win32.UI.Shell;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

internal sealed class DesktopLauncher : IDesktopLauncher
{
    public Result<DesktopLaunch> Launch(string path)
    {
        if (!HasApplication(Path.GetExtension(path)))
        {
            return DesktopReportErrors.NotInstalled;
        }

        var startInfo = new ProcessStartInfo(path)
        {
            UseShellExecute = true,
        };

        try
        {
            using var process = Process.Start(startInfo);

            return new DesktopLaunch(process?.Id);
        }
        catch (Win32Exception exception)
        {
            return DesktopReportErrors.OpenFailed(exception);
        }
    }

    /// <summary>
    /// Determines whether Windows has an application for a file type. If it has none, opening a file of that type
    /// doesn't fail: Windows asks the user to pick an application.
    /// </summary>
    private static bool HasApplication(string extension)
    {
        uint length = 0;
        var result = PInvoke.AssocQueryString(
            // Without this flag, a file type that has no application gets the one behind the "Pick an app" dialog.
            ASSOCF.ASSOCF_INIT_IGNOREUNKNOWN,
            ASSOCSTR.ASSOCSTR_PROGID,
            extension,
            pszExtra: null,
            pszOut: null,
            ref length);

        return result.Succeeded;
    }
}
