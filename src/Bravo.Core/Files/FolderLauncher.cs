using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Bravo.Core.Files;

internal sealed class FolderLauncher : IFolderLauncher
{
    public Result Launch(string path)
    {
        // Windows would open or run a file with the same name.
        if (!Directory.Exists(path))
        {
            return FileErrors.FolderNotFound;
        }

        // Without the separator, Windows looks for a program first: for the folder "Reports", it can run "Reports.exe".
        var folderPath = Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;
        var startInfo = new ProcessStartInfo(folderPath)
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
            return FileErrors.FolderOpenFailed(exception);
        }
    }
}
