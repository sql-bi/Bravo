using System.IO;
using WixToolset.Dtf.WindowsInstaller;

namespace Bravo.Installer.Actions
{
    public static class ExternalToolRegistration
    {
        /// <summary>
        /// Writes the path of Bravo.exe to the file that registers Bravo as an external tool in Power BI Desktop.
        /// </summary>
        [CustomAction]
        public static ActionResult WriteBravoPath(Session session)
        {
            // The data is the path of the registration file and the path of Bravo.exe, separated by a vertical bar.
            var paths = session["CustomActionData"].Split('|');
            var registrationFile = paths[0];
            // Backslashes are the only characters in a Windows path that must be escaped in JSON.
            var bravoPath = paths[1].Replace(@"\", @"\\");

            var registration = File.ReadAllText(registrationFile);
            File.WriteAllText(registrationFile, registration.Replace("{BravoPath}", bravoPath));

            return ActionResult.Success;
        }
    }
}
