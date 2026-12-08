using System;
using WixToolset.Dtf.WindowsInstaller;

namespace Bravo.Setup
{
    // Each entry point reads its custom action data and makes one call. It catches no exception, because DTF writes
    // an unhandled exception to the Windows Installer log and the packages ignore the failure (Return="ignore").
    // The packages call the entry points by name, so never rename one.
    /// <summary>
    /// Provides the custom actions that the MSI packages run.
    /// </summary>
    public static class CustomActions
    {
        // The longest time that an installation or an uninstall waits for a telemetry event to be sent.
        private static readonly TimeSpan s_sendTimeout = TimeSpan.FromSeconds(5);

        /// <summary>
        /// Registers the application as a Power BI Desktop external tool.
        /// </summary>
        /// <remarks>
        /// The custom action data is the path of the registration file and the path of the executable, separated by
        /// a vertical bar. Paths aren't passed as <c>key=value;key=value</c>, the format that
        /// <see cref="Session.CustomActionData"/> parses, because a Windows path can contain a semicolon but not a
        /// vertical bar.
        /// </remarks>
        [CustomAction]
        public static ActionResult RegisterExternalTool(Session session)
        {
            var paths = session["CustomActionData"].Split('|');
            ExternalToolRegistration.Register(paths[0], paths[1]);
            return ActionResult.Success;
        }

        /// <summary>
        /// Deletes the external tool registration file whose path is the custom action data.
        /// </summary>
        [CustomAction]
        public static ActionResult UnregisterExternalTool(Session session)
        {
            ExternalToolRegistration.Unregister(session["CustomActionData"]);
            return ActionResult.Success;
        }

        /// <summary>
        /// Sends the <c>Install</c> telemetry event if the installing user enabled the installer's telemetry.
        /// </summary>
        [CustomAction]
        public static ActionResult ReportInstall(Session session)
        {
            InstallationTelemetry.ReportInstall(session.CustomActionData, GetConnectionString(), s_sendTimeout);
            return ActionResult.Success;
        }

        /// <summary>
        /// Sends the <c>Uninstall</c> telemetry event if the installing user enabled the installer's telemetry.
        /// </summary>
        [CustomAction]
        public static ActionResult ReportUninstall(Session session)
        {
            InstallationTelemetry.ReportUninstall(session.CustomActionData, GetConnectionString(), s_sendTimeout);
            return ActionResult.Success;
        }

        /// <summary>
        /// Deletes the application data directory in the local application data folder that the custom action
        /// data specifies.
        /// </summary>
        [CustomAction]
        public static ActionResult RemoveUserData(Session session)
        {
            AppDataDirectory.Delete(session["CustomActionData"]);
            return ActionResult.Success;
        }

        private static string GetConnectionString()
        {
            return InstallationTelemetry.GetConnectionString(typeof(CustomActions).Assembly);
        }
    }
}
