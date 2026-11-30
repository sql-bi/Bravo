using System;
using Bravo.Desktop.Telemetry;
using Bravo.Setup.ExternalTools;
using Bravo.Setup.Telemetry;
using Bravo.Setup.UserData;
using WixToolset.Dtf.WindowsInstaller;

namespace Bravo.Setup
{
    /// <summary>
    /// The entry points of the actions that the installer packages run, each in a process of its own. An action
    /// reads the data that the package sets for it and does its work. It catches nothing: DTF writes an exception
    /// in the log of the installation and fails the action, and the packages ignore how an action ends.
    /// </summary>
    public static class CustomActions
    {
        // How long an installation waits for an event to be sent.
        private static readonly TimeSpan s_sendTimeout = TimeSpan.FromSeconds(5);

        [CustomAction]
        public static ActionResult RegisterExternalTool(Session session)
        {
            var paths = ReadPaths(session);
            ExternalToolRegistration.Register(toolFile: paths[0], executable: paths[1]);
            return ActionResult.Success;
        }

        [CustomAction]
        public static ActionResult UnregisterExternalTool(Session session)
        {
            var paths = ReadPaths(session);
            ExternalToolRegistration.Unregister(toolFile: paths[0]);
            return ActionResult.Success;
        }

        [CustomAction]
        public static ActionResult ReportInstall(Session session)
        {
            return Report(session, "Install");
        }

        [CustomAction]
        public static ActionResult ReportUninstall(Session session)
        {
            return Report(session, "Uninstall");
        }

        [CustomAction]
        public static ActionResult RemoveUserData(Session session)
        {
            var paths = ReadPaths(session);
            UserDataFolder.Remove(localApplicationData: paths[0]);
            return ActionResult.Success;
        }

        // The data of an action that takes paths is the paths alone, with a vertical bar between two, which no
        // path of Windows holds. The keys and values of DTF end a value at a semicolon, which the name of a folder
        // can hold.
        private static string[] ReadPaths(Session session)
        {
            const char Separator = '|';
            return session["CustomActionData"].Split(Separator);
        }

        private static ActionResult Report(Session session, string eventName)
        {
            InstallationTelemetry.Report(eventName, session.CustomActionData, ReleaseTelemetry.ConnectionString, s_sendTimeout);
            return ActionResult.Success;
        }
    }
}
