using System;
using System.Net;
using System.Threading.Tasks;
using Bravo.Desktop.Telemetry;
using Microsoft.ApplicationInsights;
using Microsoft.ApplicationInsights.Channel;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.ApplicationInsights.Extensibility.Implementation;
using WixToolset.Dtf.WindowsInstaller;

namespace Bravo.Setup.Telemetry
{
    // The names, context values and properties of the events are those of 1.0.x, so that queries can count the
    // installations of all versions together.
    /// <summary>
    /// The telemetry events of the installer, <c>Install</c> and <c>Uninstall</c>.
    /// </summary>
    /// <remarks>
    /// An event is sent with the Application Insights SDK through the system proxy, with the Windows credentials of
    /// the installing user (<c>CustomAction.config</c>).
    /// </remarks>
    internal static class InstallationTelemetry
    {
        // The ProductName property of the 1.0.x events. It stays "Bravo" whatever product name a package displays.
        private const string ProductName = "Bravo";

        /// <summary>
        /// The value of <c>TelemetryEnabled</c> in the custom action data when the installing user enabled the
        /// telemetry of the installer.
        /// </summary>
        /// <remarks>
        /// Any other value disables it.
        /// </remarks>
        private const string Enabled = "1";

        /// <summary>
        /// Sends the event if <paramref name="data"/> has <c>TelemetryEnabled=1</c>, which the package sets from
        /// its <c>INSTALLERTELEMETRYENABLED</c> property: the choice of the installing user.
        /// </summary>
        /// <remarks>
        /// As in 1.0.x, only that choice decides: the <c>TelemetryEnabled</c> policy applies to the application,
        /// not to the installer.
        /// </remarks>
        public static void Report(string eventName, CustomActionData data, string connectionString, TimeSpan timeout)
        {
            // The event is created before the check, so that every installation reads the custom action data and
            // loads the SDK assembly, even when it sends nothing. The package tests install with the telemetry of
            // the installer disabled, and would otherwise never run this code.
            var operatingSystem = Environment.OSVersion.ToString();
            var item = CreateEvent(eventName, data, Environment.MachineName, Environment.UserName, operatingSystem);

            if (data.TryGetValue("TelemetryEnabled", out var telemetryEnabled) && telemetryEnabled == Enabled)
            {
                Send(item, connectionString, timeout);
            }
        }

        /// <summary>
        /// Creates the event, with hashes in place of the computer name and the user name
        /// (<see cref="TelemetryIdentity"/>).
        /// </summary>
        public static EventTelemetry CreateEvent(string eventName, CustomActionData data, string machineName, string userName, string operatingSystem)
        {
            var version = data["ProductVersion"];
            var item = new EventTelemetry(eventName);
            item.Context.User.Id = TelemetryIdentity.UserId(machineName, userName);
            item.Context.Session.Id = Guid.NewGuid().ToString();
            item.Context.Device.OperatingSystem = operatingSystem;
            item.Context.Component.Version = version;

            // Both properties are set: the SDK fills an empty RoleInstance with the host name of the computer, and
            // an empty NodeName too when RoleInstance has a value.
            var roleInstance = TelemetryIdentity.RoleInstance(machineName);
            item.Context.Cloud.RoleInstance = roleInstance;
            item.Context.GetInternalContext().NodeName = roleInstance;

            item.Properties["InstallScope"] = data["Scope"];
            item.Properties["ProductName"] = ProductName;
            item.Properties["Version"] = version;
            item.Properties["Build"] = data["ProductBuild"];
            return item;
        }

        /// <summary>
        /// Sends <paramref name="item"/> once and returns after at most <paramref name="timeout"/>, so that a slow
        /// network does not delay the installation.
        /// </summary>
        /// <remarks>
        /// An event that is not sent by then is lost. A network error is not thrown.
        /// </remarks>
        public static void Send(EventTelemetry item, string connectionString, TimeSpan timeout)
        {
            // A custom action runs with the default security protocols of .NET Framework 4.0, which do not include
            // TLS 1.2: add it. The value 0 is left unchanged: it means that Windows chooses the protocols, TLS 1.2
            // included. SecurityProtocolType names it SystemDefault only from .NET Framework 4.7.
            const SecurityProtocolType SystemDefault = 0;
            if (ServicePointManager.SecurityProtocol != SystemDefault)
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }

            // Not TelemetryConfiguration.CreateDefault(), which reads a configuration file and environment
            // variables: this configuration sends the item it is given, unchanged. InMemoryChannel writes nothing
            // to disk. The channel is not disposed: InMemoryChannel.Dispose() flushes again, and would block on a
            // send that is still running after the timeout.
            var channel = new InMemoryChannel();
            using (var configuration = new TelemetryConfiguration { ConnectionString = connectionString, TelemetryChannel = channel })
            {
                new TelemetryClient(configuration).TrackEvent(item);

                // Flush runs on a thread pool thread, and this thread waits for it for at most the timeout: the
                // timeout that Flush applies to the HTTP request does not cover a proxy auto-configuration (PAC)
                // script, which the system proxy runs before the request. The custom action returns after the
                // wait, and a send that is still running ends with the process of the action.
                _ = Task.Run(() => channel.Flush(timeout)).Wait(timeout);
            }
        }
    }
}
