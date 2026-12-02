using System;
using System.IO;

namespace Bravo.Setup.UserData
{
    /// <summary>
    /// The data folder of the installed application for one user: the <c>Bravo</c> folder in the local application
    /// data folder, which holds the user settings file, the log files and the WebView2 user data folder.
    /// </summary>
    internal static class UserDataFolder
    {
        // The name that a release build of the application gives its data folder (BuildIdentity.DataFolderName in
        // Bravo.Desktop). It is a constant here, and the package passes only the local application data folder:
        // whatever CustomActionData contains, the library deletes no folder with another name.
        private const string Name = "Bravo";

        /// <summary>
        /// Deletes the data folder in <paramref name="localApplicationData"/> with its content, and nothing else in
        /// that folder.
        /// </summary>
        /// <remarks>
        /// Does nothing if the data folder does not exist.
        /// </remarks>
        /// <exception cref="ArgumentException"><paramref name="localApplicationData"/> is not a rooted path.</exception>
        public static void Remove(string localApplicationData)
        {
            // Path.Combine with an empty or relative path returns a relative path: with an empty CustomActionData
            // this method would delete a "Bravo" folder in the current directory.
            if (!Path.IsPathRooted(localApplicationData))
            {
                throw new ArgumentException($"'{localApplicationData}' is not the path of a folder of local application data.", nameof(localApplicationData));
            }

            var folder = Path.Combine(localApplicationData, Name);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
