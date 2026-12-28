using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Bravo.Core.Files;

internal sealed class FileLauncher : IFileLauncher
{
    public Result LaunchFile(string path)
    {
        return File.Exists(path) ? Launch(path, FileErrors.FileOpenFailed) : FileErrors.FileNotFound;
    }

    public Result LaunchFolder(string path)
    {
        // Windows would open or run a file with the same name.
        if (!Directory.Exists(path))
        {
            return FileErrors.FolderNotFound;
        }

        // Without the separator, Windows looks for a program first: for the folder "Reports", it can run "Reports.exe".
        var folderPath = Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;

        return Launch(folderPath, FileErrors.FolderOpenFailed);
    }

    private static Result Launch(string path, Func<Win32Exception, Error> createError)
    {
        var startInfo = new ProcessStartInfo(path)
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
            return createError(exception);
        }
    }
}
