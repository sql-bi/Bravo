using System;
using System.IO;

namespace Bravo.Setup.UserData
{
    /// <summary>
    /// The folder where the application keeps the data of a user: settings, the profile of the webview, logs. Its
    /// name is fixed, and the caller says which folder of local application data it is in.
    /// </summary>
    internal static class UserDataFolder
    {
        /// <summary>
        /// The name of the data folder of the installed application. It is here and not in the package, so that no
        /// data of an action makes the library remove another folder.
        /// </summary>
        private const string Name = "Bravo";

        /// <summary>
        /// Removes the data folder of the application with everything in it, and nothing else of the folder that it
        /// is in. A folder that is not there is not an error.
        /// </summary>
        public static void Remove(string localApplicationData)
        {
            // A property that has no value would name the data folder of the current folder.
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
