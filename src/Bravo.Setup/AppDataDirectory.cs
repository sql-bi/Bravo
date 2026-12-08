using System;
using System.IO;

namespace Bravo.Setup
{
    /// <summary>
    /// Deletes a user's application data directory, which holds the user settings file, the log files, the WebView2
    /// user data folder, and the other files that the application writes.
    /// </summary>
    internal static class AppDataDirectory
    {
        // The directory where a release build stores its data, in the local application data folder. The packages
        // pass only the local application data folder, so the library can't delete a directory with another name,
        // such as the Bravo.Development directory of a development build.
        private const string Name = "Bravo";

        /// <summary>
        /// Deletes the data directory in <paramref name="localAppDataFolder"/> and its contents, if it exists.
        /// </summary>
        /// <param name="localAppDataFolder">
        /// The user's local application data folder, which is the <c>LocalAppDataFolder</c> property of Windows
        /// Installer.
        /// </param>
        /// <exception cref="ArgumentException">
        /// <paramref name="localAppDataFolder"/> isn't a fully qualified path.
        /// </exception>
        /// <exception cref="IOException">A file in the data directory is in use.</exception>
        public static void Delete(string localAppDataFolder)
        {
            if (!IsPathFullyQualified(localAppDataFolder))
            {
                throw new ArgumentException($"'{localAppDataFolder}' isn't a fully qualified path.", nameof(localAppDataFolder));
            }

            var path = Path.Combine(localAppDataFolder, Name);
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }

        // Mirrors Path.IsPathFullyQualified on Windows, which .NET Framework doesn't have
        // (https://github.com/dotnet/runtime/blob/main/src/libraries/Common/src/System/IO/PathInternal.Windows.cs). A
        // path is fully qualified if it starts with a drive letter, a colon, and a separator, or with two separators
        // or "\?" for a UNC or device path. Path.IsPathRooted also accepts "C:Bravo" and "\Bravo", which are relative
        // to the current directory or drive.
        private static bool IsPathFullyQualified(string path)
        {
            if (path == null || path.Length < 2)
            {
                return false;
            }

            if (IsDirectorySeparator(path[0]))
            {
                return path[1] == '?' || IsDirectorySeparator(path[1]);
            }

            return path.Length >= 3
                && path[1] == Path.VolumeSeparatorChar
                && IsDirectorySeparator(path[2])
                && ((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z'));
        }

        private static bool IsDirectorySeparator(char c)
        {
            return c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar;
        }
    }
}
