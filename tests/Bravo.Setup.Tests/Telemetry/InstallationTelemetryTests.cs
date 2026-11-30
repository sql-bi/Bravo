using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Setup.Telemetry;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.ApplicationInsights.Extensibility.Implementation;
using CustomActionData = WixToolset.Dtf.WindowsInstaller.CustomActionData;
using Xunit;

namespace Bravo.Setup.Tests.Telemetry
{
    /// <summary>
    /// The data of an action is written as the package writes it. What is sent goes to the loopback address.
    /// </summary>
    public sealed class InstallationTelemetryTests
    {
        private const string MachineName = "LAPTOP-12C9A7VU";
        private const string MachineNameHash = "caaaedeae4418d9d85ff709d95845fe47b6055ceefaacf9072d583129f6d71f7";
        private const string OperatingSystem = "Microsoft Windows NT 6.2.9200.0";
        private const string PackageData = "Scope=perMachine;ProductVersion=1.1.0;ProductBuild=1.1.0.12345";

        [Fact]
        public void CreateEvent_CarriesTheContextOfVersion10()
        {
            var item = CreateEvent("Install");

            Assert.Equal("e4f87d099028e128ea2b413f4fa6fc741426bef314de588b0920e89f22015bd0", item.Context.User.Id);
            Assert.Equal(OperatingSystem, item.Context.Device.OperatingSystem);
            Assert.Equal("1.1.0", item.Context.Component.Version);
        }

        [Theory]
        [InlineData("Install")]
        [InlineData("Uninstall")]
        public void CreateEvent_CarriesTheNameAndThePropertiesOfVersion10(string eventName)
        {
            var item = CreateEvent(eventName);

            var properties = new Dictionary<string, string>
            {
                ["InstallScope"] = "perMachine",
                ["ProductName"] = "Bravo",
                ["Version"] = "1.1.0",
                ["Build"] = "1.1.0.12345",
            };
            Assert.Equal(eventName, item.Name);
            Assert.Equal(properties, item.Properties);
        }

        // The SDK sends the name of the computer in two tags that are left empty.
        [Fact]
        public void CreateEvent_PutsTheHashOfTheMachineInPlaceOfItsName()
        {
            var item = CreateEvent("Install");

            Assert.Equal(MachineNameHash, item.Context.Cloud.RoleInstance);
            Assert.Equal(MachineNameHash, item.Context.GetInternalContext().NodeName);
        }

        [Fact]
        public void CreateEvent_Twice_GivesEachEventASessionOfItsOwn()
        {
            var first = CreateEvent("Install");
            var second = CreateEvent("Install");

            Assert.True(Guid.TryParse(first.Context.Session.Id, out _));
            Assert.NotEqual(first.Context.Session.Id, second.Context.Session.Id);
        }

        [Fact]
        public void Report_TelemetryEnabled_PostsTheEventBeforeItReturns()
        {
            using (var ingestion = new TestIngestion())
            {
                InstallationTelemetry.Report("Uninstall", Data("1"), ingestion.ConnectionString, TimeSpan.FromSeconds(30));

                var item = Assert.Single(ingestion.Items);
                Assert.Equal(TestIngestion.InstrumentationKey, JsonTree.ReadString(item, "iKey"));
                Assert.Equal("Uninstall", JsonTree.ReadString(item, "data", "baseData", "name"));
            }
        }

        [Fact]
        public void Report_TelemetryEnabled_SendsNoNameOfTheMachine()
        {
            using (var ingestion = new TestIngestion())
            {
                InstallationTelemetry.Report("Install", Data("1"), ingestion.ConnectionString, TimeSpan.FromSeconds(30));

                var body = Assert.Single(ingestion.Bodies);
                Assert.DoesNotContain(Environment.MachineName, body, StringComparison.OrdinalIgnoreCase);
            }
        }

        // The property of the choice is empty when it was turned off in the dialog.
        [Theory]
        [InlineData(PackageData + ";TelemetryEnabled=0")]
        [InlineData(PackageData + ";TelemetryEnabled=")]
        [InlineData(PackageData + ";TelemetryEnabled=yes")]
        [InlineData(PackageData)]
        public void Report_TelemetryNotEnabled_SendsNothing(string data)
        {
            using (var ingestion = new TestIngestion())
            {
                InstallationTelemetry.Report("Install", new CustomActionData(data), ingestion.ConnectionString, TimeSpan.FromSeconds(30));

                Assert.Empty(ingestion.Bodies);
            }
        }

        // The packages that continuous integration installs send nothing: a key that the package and the library
        // name differently fails their action all the same, and the test of the packages sees it.
        [Fact]
        public void Report_DataWithoutAKeyOfThePackage_ThrowsWhateverWasChosen()
        {
            var data = new CustomActionData("Scope=perMachine;ProductVersion=1.1.0;TelemetryEnabled=0");
            using (var ingestion = new TestIngestion())
            {
                Assert.Throws<KeyNotFoundException>(() => InstallationTelemetry.Report("Install", data, ingestion.ConnectionString, TimeSpan.FromSeconds(30)));
            }
        }

        // The connection is accepted, and the request never answered.
        [Fact]
        public async Task Send_EndpointThatNeverAnswers_ReturnsAfterTheTimeout()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var accepting = listener.AcceptTcpClientAsync();
                var watch = Stopwatch.StartNew();

                InstallationTelemetry.Send(CreateEvent("Install"), ConnectionString(listener), TimeSpan.FromSeconds(1));
                var elapsed = watch.Elapsed;

                // The first request of a process can take longer than the timeout to reach the endpoint: the send
                // that goes on after it connects all the same.
                var waiting = Task.Delay(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
                var completed = await Task.WhenAny(accepting, waiting);

                Assert.InRange(elapsed, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(10));
                Assert.True(completed == accepting, "The send did not connect to the endpoint.");
                (await accepting).Dispose();
            }
            finally
            {
                listener.Stop();
            }
        }

        // Each connection is reset as soon as it is accepted: the send fails long before the timeout, and an error
        // that the SDK let out would reach the caller. A refused connection would take seconds, which Windows
        // spends trying again.
        [Fact]
        public async Task Send_EndpointThatResetsTheConnection_ReturnsWithoutThrowing()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var accepted = 0;
                var resetting = ResetConnectionsAsync(listener, () => Interlocked.Increment(ref accepted));
                var watch = Stopwatch.StartNew();

                var exception = Record.Exception(() => InstallationTelemetry.Send(CreateEvent("Install"), ConnectionString(listener), TimeSpan.FromSeconds(30)));

                Assert.Null(exception);
                Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
                Assert.True(Volatile.Read(ref accepted) > 0, "The send did not connect to the endpoint.");
                listener.Stop();
                await resetting;
            }
            finally
            {
                listener.Stop();
            }
        }

        private static CustomActionData Data(string telemetryEnabled)
        {
            return new CustomActionData($"{PackageData};TelemetryEnabled={telemetryEnabled}");
        }

        private static EventTelemetry CreateEvent(string eventName)
        {
            return InstallationTelemetry.CreateEvent(eventName, Data("1"), MachineName, "SYSTEM", OperatingSystem);
        }

        private static string ConnectionString(TcpListener listener)
        {
            return TestIngestion.ConnectionStringFor(((IPEndPoint)listener.LocalEndpoint).Port);
        }

        // Until the listener stops.
        private static async Task ResetConnectionsAsync(TcpListener listener, Action onAccepted)
        {
            try
            {
                while (true)
                {
                    using (var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false))
                    {
                        onAccepted();
                        client.LingerState = new LingerOption(true, 0);
                    }
                }
            }
            catch (Exception exception) when (exception is SocketException || exception is ObjectDisposedException || exception is InvalidOperationException)
            {
                // The test has ended, and the listener was stopped.
            }
        }
    }
}
