using System;
using Bravo.Desktop.Telemetry;
using Bravo.Setup.ExternalTools;
using Bravo.Setup.Telemetry;
using Bravo.Setup.UserData;
using WixToolset.Dtf.WindowsInstaller;

namespace Bravo.Setup
{
    // An entry point reads its CustomActionData, calls the class that does the work and returns Success. It
    // catches no exception, on purpose: DTF writes an unhandled exception with its stack trace to the Windows
    // Installer log and fails the custom action, and the packages ignore that failure (Return="ignore"). The
    // installation goes on, and its log says what went wrong. Windows Installer formats a log message: text in
    // square brackets, such as "[name]" in a path, is taken for a property reference and is missing from the
    // logged exception (https://learn.microsoft.com/windows/win32/msi/formatted).
    //
    // DTF runs a custom action in a rundll32.exe process that ends with the custom action: no code of this
    // library is loaded into the Windows Installer process.
    //
    // The library finds no folder itself and reads no registry value: the package passes every path in
    // CustomActionData, so a test passes a temporary folder. No test calls an entry point, which needs a Windows
    // Installer session: the package tests (installer/tests/Test-Packages.ps1) run them.
    //
    // To add a custom action: add a method with [CustomAction] here. In installer/Package.wxs, add a CustomAction
    // element whose DllEntry is the name of the method, a SetProperty element for its CustomActionData, and a
    // Custom element in InstallExecuteSequence.
    /// <summary>
    /// The custom action entry points that the MSI packages call.
    /// </summary>
    public static class CustomActions
    {
        /// <summary>
        /// The longest time that an installation or an uninstall waits for a telemetry event to be sent.
        /// </summary>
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

        private static string[] ReadPaths(Session session)
        {
            // Paths are passed as "path1|path2", not in the "Key=value;Key=value" format of
            // Session.CustomActionData: a Windows path can contain a semicolon, which ends a value in that format,
            // and cannot contain a vertical bar.
            return session["CustomActionData"].Split(separator: '|');
        }

        private static ActionResult Report(Session session, string eventName)
        {
            InstallationTelemetry.Report(eventName, session.CustomActionData, ReleaseTelemetry.ConnectionString, s_sendTimeout);
            return ActionResult.Success;
        }
    }
}
