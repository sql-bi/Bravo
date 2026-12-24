using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using WixToolset.Dtf.WindowsInstaller;

namespace Bravo.Installer.Actions
{
    public static class CustomActions
    {
        /// <summary>
        /// Registers Bravo as an external tool in Power BI Desktop. The package installs a placeholder for the
        /// registration file, and this action writes its contents.
        /// </summary>
        [CustomAction]
        public static ActionResult RegisterExternalTool(Session session)
        {
            var bravoPath = session.CustomActionData["BravoPath"];
            var registrationPath = session.CustomActionData["RegistrationPath"];

            // WiX extracts this project's content files to a temporary folder and runs the action there.
            var icon = File.ReadAllBytes("bravo.png");
            var iconData = $"image/png;base64,{Convert.ToBase64String(icon)}";

            // https://learn.microsoft.com/power-bi/transform-model/desktop-external-tools-register
            var registration = new Dictionary<string, string>
            {
                // Don't change the name or the arguments: deployment scripts and other installers might depend on them.
                ["name"] = "Bravo",
                ["description"] = "Launch Bravo for Power BI to analyze your model, format DAX, create date tables, and export data.",
                ["path"] = bravoPath,
                ["arguments"] = "--server=\"%server%\" --database=\"%database%\"",
                ["iconData"] = iconData,
            };
            File.WriteAllText(registrationPath, new JavaScriptSerializer().Serialize(registration));

            return ActionResult.Success;
        }
    }
}
