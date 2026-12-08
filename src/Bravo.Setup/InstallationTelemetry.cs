using System;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using Bravo.Core.Telemetry;
using Microsoft.ApplicationInsights;
using Microsoft.ApplicationInsights.Channel;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.ApplicationInsights.Extensibility.Implementation;
using WixToolset.Dtf.WindowsInstaller;

namespace Bravo.Setup
{
    /// <summary>
    /// Sends the installer's telemetry events, <c>Install</c> and <c>Uninstall</c>.
    /// </summary>
    /// <remarks>
    /// Every released version sends the events with the same names, context, and properties, so that queries can
    /// count the installations of all versions together.
    /// </remarks>
    internal static class InstallationTelemetry
    {
        // The assembly metadata key for the Application Insights connection string, which only a release build has
        // (src/Telemetry.props).
        private const string ConnectionStringMetadataName = "BravoTelemetryConnectionString";

        // The ProductName property. It stays "Bravo" whatever product name a package displays.
        private const string ProductName = "Bravo";

        /// <summary>
        /// Gets the Application Insights connection string that the build wrote to the assembly metadata.
        /// </summary>
        /// <returns>
        /// <see langword="null"/> for a development build, which doesn't contain the connection string and
        /// therefore sends no event.
        /// </returns>
        public static string GetConnectionString(Assembly assembly)
        {
            var connectionString = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(metadata => metadata.Key == ConnectionStringMetadataName)?.Value;

            return string.IsNullOrWhiteSpace(connectionString) ? null : connectionString;
        }

        /// <summary>
        /// Sends the <c>Install</c> event if <paramref name="data"/> has <c>TelemetryEnabled=1</c>, and returns after
        /// at most <paramref name="timeout"/>.
        /// </summary>
        /// <exception cref="System.Collections.Generic.KeyNotFoundException">
        /// <paramref name="data"/> is missing a key, whether or not the event is sent.
        /// </exception>
        public static void ReportInstall(CustomActionData data, string connectionString, TimeSpan timeout)
        {
            Report("Install", data, connectionString, timeout);
        }

        /// <summary>
        /// Sends the <c>Uninstall</c> event if <paramref name="data"/> has <c>TelemetryEnabled=1</c>, and returns
        /// after at most <paramref name="timeout"/>.
        /// </summary>
        /// <exception cref="System.Collections.Generic.KeyNotFoundException">
        /// <paramref name="data"/> is missing a key, whether or not the event is sent.
        /// </exception>
        public static void ReportUninstall(CustomActionData data, string connectionString, TimeSpan timeout)
        {
            Report("Uninstall", data, connectionString, timeout);
        }

        private static void Report(string eventName, CustomActionData data, string connectionString, TimeSpan timeout)
        {
            // Read every key before deciding whether to send the event, so that a key that the package and the
            // library name differently fails the custom action even when the event isn't sent.
            var item = CreateEvent(eventName, data);
            var telemetryEnabled = data["TelemetryEnabled"];

            // Only the installing user's choice in the installer decides. The TelemetryEnabled policy applies to
            // the application, not to the installer.
            if (connectionString != null && telemetryEnabled == "1")
            {
                Send(item, connectionString, timeout);
            }
        }

        private static EventTelemetry CreateEvent(string eventName, CustomActionData data)
        {
            var version = data["ProductVersion"];
            var item = new EventTelemetry(eventName);
            item.Context.User.Id = TelemetryIdentity.GetUserId(Environment.MachineName, Environment.UserName);
            item.Context.Session.Id = Guid.NewGuid().ToString();
            item.Context.Device.OperatingSystem = Environment.OSVersion.ToString();
            item.Context.Component.Version = version;

            // Set both, because the SDK sends the computer name in whichever one is left empty.
            var roleInstance = TelemetryIdentity.GetRoleInstance(Environment.MachineName);
            item.Context.Cloud.RoleInstance = roleInstance;
            item.Context.GetInternalContext().NodeName = roleInstance;

            item.Properties["InstallScope"] = data["Scope"];
            item.Properties["ProductName"] = ProductName;
            item.Properties["Version"] = version;
            item.Properties["Build"] = data["ProductBuild"];
            return item;
        }

        private static void Send(EventTelemetry item, string connectionString, TimeSpan timeout)
        {
            // DTF sets no target framework for the application domain of a custom action, so the domain can get the
            // TLS defaults of .NET Framework 4.0, which don't include TLS 1.2. Add it, but leave 0 as it is, because it
            // means that Windows chooses the protocols, TLS 1.2 included. SecurityProtocolType names 0 SystemDefault
            // only from .NET Framework 4.7.
            const SecurityProtocolType SystemDefault = 0;
            if (ServicePointManager.SecurityProtocol != SystemDefault)
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }

            // Don't use TelemetryConfiguration.CreateDefault(), which reads a configuration file and environment
            // variables. This configuration sends the item it's given, unchanged, and InMemoryChannel writes nothing
            // to disk. Don't dispose the channel, because InMemoryChannel.Dispose() flushes again and would block on
            // a send that is still running after the timeout.
            var channel = new InMemoryChannel();
            using (var configuration = new TelemetryConfiguration { ConnectionString = connectionString, TelemetryChannel = channel })
            {
                new TelemetryClient(configuration).TrackEvent(item);

                // Flush on a thread pool thread and wait for at most the timeout on this one, so that the custom action
                // returns in time whatever the SDK and the system proxy do, including a proxy auto-configuration (PAC)
                // script that runs before the request. A send that is still running after the wait is abandoned. DTF
                // unloads the application domain of the custom action when the entry point returns.
                _ = Task.Run(() => channel.Flush(timeout)).Wait(timeout);
            }
        }
    }
}
