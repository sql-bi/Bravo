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
    /// <summary>
    /// The events of the installer, <c>Install</c> and <c>Uninstall</c>, with the names, the context and the
    /// properties of 1.0.x: the counts of one version and of the other are compared by them. An event is sent with
    /// the SDK of Application Insights, through the default proxy, which <c>CustomAction.config</c> gives the
    /// Windows credentials of who installs.
    /// </summary>
    internal static class InstallationTelemetry
    {
        // The name of the product in the events of 1.0.x, whatever name a package shows.
        private const string ProductName = "Bravo";

        // The value of TelemetryEnabled when who installs chose to send: anything else is a no.
        private const string Enabled = "1";

        /// <summary>
        /// Sends an event when the data of the action, which says what the package is, also says that who installs
        /// chose to. As in 1.0.x that choice alone decides: the policies of an administrator are for the
        /// application.
        /// </summary>
        public static void Report(string eventName, CustomActionData data, string connectionString, TimeSpan timeout)
        {
            // Before the choice: an action reads its data and loads the SDK whatever was chosen, so that every
            // installation proves both, also one that sends nothing, as each one of the tests of the packages.
            var operatingSystem = Environment.OSVersion.ToString();
            var item = CreateEvent(eventName, data, Environment.MachineName, Environment.UserName, operatingSystem);

            if (data.TryGetValue("TelemetryEnabled", out var telemetryEnabled) && telemetryEnabled == Enabled)
            {
                Send(item, connectionString, timeout);
            }
        }

        /// <summary>
        /// An event of a package. Hashes stand for the names of the machine and of the account.
        /// </summary>
        public static EventTelemetry CreateEvent(string eventName, CustomActionData data, string machineName, string userName, string operatingSystem)
        {
            var version = data["ProductVersion"];
            var item = new EventTelemetry(eventName);
            item.Context.User.Id = TelemetryIdentity.UserId(machineName, userName);
            item.Context.Session.Id = Guid.NewGuid().ToString();
            item.Context.Device.OperatingSystem = operatingSystem;
            item.Context.Component.Version = version;

            // In place of the name of the computer, which the SDK sends when they are empty.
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
        /// Sends an event. An installation does not wait for the network: the send returns after the timeout at
        /// the latest, an event that was not sent by then is lost, and an error of the network is not thrown.
        /// </summary>
        public static void Send(EventTelemetry item, string connectionString, TimeSpan timeout)
        {
            // An action gets the protocols of .NET Framework 4.0, which have no TLS 1.2; the default of the system
            // has it. SecurityProtocolType names that default from .NET Framework 4.7 on.
            const SecurityProtocolType SystemDefault = 0;
            if (ServicePointManager.SecurityProtocol != SystemDefault)
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }

            // Not CreateDefault, which reads a file of configuration and adds the modules of a server: the channel
            // in memory sends the item it is given, and keeps nothing on the disk. The channel is not disposed: its
            // Dispose flushes again, and would wait for a send that goes on after the timeout.
            var channel = new InMemoryChannel();
            using (var configuration = new TelemetryConfiguration { ConnectionString = connectionString, TelemetryChannel = channel })
            {
                new TelemetryClient(configuration).TrackEvent(item);

                // On a thread of the pool: a script of the proxy of the system runs before the request, and no
                // timeout of the request reaches it. The action ends after the wait, and a send that goes on ends
                // with its process.
                _ = Task.Run(() => channel.Flush(timeout)).Wait(timeout);
            }
        }
    }
}
