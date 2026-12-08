using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading.Tasks;
using System.Xml.Linq;
using Bravo.Core.Telemetry;
using Xunit;
using CustomActionData = WixToolset.Dtf.WindowsInstaller.CustomActionData;

namespace Bravo.Setup.Tests
{
    /// <summary>
    /// The custom action data has the format that the MSI packages write. Everything that a test sends goes to the
    /// loopback address.
    /// </summary>
    public sealed class InstallationTelemetryTests
    {
        private const string PackageData = "Scope=perMachine;ProductVersion=1.1.0;ProductBuild=1.1.0.12345";

        private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

        [Fact]
        public void ReportInstall_TelemetryEnabled_SendsAnInstallEventBeforeItReturns()
        {
            var item = ReportAndReadItem(InstallationTelemetry.ReportInstall);

            Assert.Equal(TestIngestion.InstrumentationKey, JsonTree.ReadString(item, "iKey"));
            Assert.Equal("Install", JsonTree.ReadString(item, "data", "baseData", "name"));
        }

        [Fact]
        public void ReportUninstall_TelemetryEnabled_SendsAnUninstallEventBeforeItReturns()
        {
            var item = ReportAndReadItem(InstallationTelemetry.ReportUninstall);

            Assert.Equal("Uninstall", JsonTree.ReadString(item, "data", "baseData", "name"));
        }

        // TelemetryIdentityTests compares the user ID with the values that released versions sent.
        [Fact]
        public void ReportInstall_TelemetryEnabled_SendsTheUserTheOperatingSystemAndTheVersion()
        {
            var item = ReportAndReadItem(InstallationTelemetry.ReportInstall);

            Assert.Equal(TelemetryIdentity.GetUserId(Environment.MachineName, Environment.UserName), JsonTree.ReadString(item, "tags", "ai.user.id"));
            Assert.Equal(Environment.OSVersion.ToString(), JsonTree.ReadString(item, "tags", "ai.device.osVersion"));
            Assert.Equal("1.1.0", JsonTree.ReadString(item, "tags", "ai.application.ver"));
        }

        [Fact]
        public void ReportInstall_TelemetryEnabled_SendsExactlyTheFourProperties()
        {
            var item = ReportAndReadItem(InstallationTelemetry.ReportInstall);

            var expected = new Dictionary<string, string>
            {
                ["InstallScope"] = "perMachine",
                ["ProductName"] = "Bravo",
                ["Version"] = "1.1.0",
                ["Build"] = "1.1.0.12345",
            };
            Assert.Equal(expected, JsonTree.ReadStrings(item, "data", "baseData", "properties"));
        }

        // The SDK sends the computer name as the role instance and the node name when they are left empty.
        [Fact]
        public void ReportInstall_TelemetryEnabled_SendsOnlyAHashOfTheComputerName()
        {
            using (var ingestion = new TestIngestion())
            {
                InstallationTelemetry.ReportInstall(Data("1"), ingestion.ConnectionString, s_timeout);

                var item = Assert.Single(ingestion.Items);
                var computerNameHash = TelemetryIdentity.GetRoleInstance(Environment.MachineName);
                Assert.Equal(computerNameHash, JsonTree.ReadString(item, "tags", "ai.cloud.roleInstance"));
                Assert.Equal(computerNameHash, JsonTree.ReadString(item, "tags", "ai.internal.nodeName"));
                Assert.DoesNotContain(Environment.MachineName, Assert.Single(ingestion.Bodies), StringComparison.OrdinalIgnoreCase);
            }
        }

        [Fact]
        public void ReportInstall_CalledTwice_SendsADifferentSessionIdEachTime()
        {
            using (var ingestion = new TestIngestion())
            {
                InstallationTelemetry.ReportInstall(Data("1"), ingestion.ConnectionString, s_timeout);
                InstallationTelemetry.ReportInstall(Data("1"), ingestion.ConnectionString, s_timeout);

                var sessionIds = ingestion.Items.Select(item => JsonTree.ReadString(item, "tags", "ai.session.id")).ToList();
                Assert.Equal(2, sessionIds.Count);
                Assert.All(sessionIds, sessionId => Assert.True(Guid.TryParse(sessionId, out _)));
                Assert.NotEqual(sessionIds[0], sessionIds[1]);
            }
        }

        // The package clears the property that holds the installing user's choice when the user disables the
        // installer's telemetry.
        [Theory]
        [InlineData("0")]
        [InlineData("")]
        [InlineData("yes")]
        public void ReportInstall_TelemetryNotEnabled_SendsNothing(string telemetryEnabled)
        {
            using (var ingestion = new TestIngestion())
            {
                InstallationTelemetry.ReportInstall(Data(telemetryEnabled), ingestion.ConnectionString, s_timeout);

                Assert.Empty(ingestion.Bodies);
            }
        }

        // A development build of the library has no connection string.
        [Fact]
        public void ReportInstall_NoConnectionString_ReturnsWithoutSending()
        {
            var exception = Record.Exception(() => InstallationTelemetry.ReportInstall(Data("1"), connectionString: null, s_timeout));

            Assert.Null(exception);
        }

        // A key that the package and the library name differently must make the custom action fail, even when the
        // installer's telemetry is disabled or the library has no connection string.
        [Theory]
        [InlineData("Scope=perMachine;ProductVersion=1.1.0;TelemetryEnabled=0")]
        [InlineData(PackageData)]
        public void ReportInstall_DataWithAMissingKey_ThrowsEvenIfItSendsNothing(string data)
        {
            Assert.Throws<KeyNotFoundException>(() => InstallationTelemetry.ReportInstall(new CustomActionData(data), connectionString: null, s_timeout));
        }

        // The endpoint accepts the connection and never responds to the request.
        [Fact]
        public async Task ReportInstall_EndpointThatNeverResponds_ReturnsAfterTheTimeout()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var accepting = listener.AcceptTcpClientAsync();
                var stopwatch = Stopwatch.StartNew();

                InstallationTelemetry.ReportInstall(Data("1"), CreateConnectionString(listener), TimeSpan.FromSeconds(1));
                var elapsed = stopwatch.Elapsed;

                // The first request of a process can take longer than the timeout to connect to the endpoint. The
                // send goes on after the timeout and still connects.
                var waiting = Task.Delay(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
                var completed = await Task.WhenAny(accepting, waiting);

                Assert.InRange(elapsed, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(10));
                Assert.True(completed == accepting, "The send didn't connect to the endpoint.");
                (await accepting).Dispose();
            }
            finally
            {
                listener.Stop();
            }
        }

        // The endpoint resets each connection as soon as it accepts it, so the send fails long before the timeout,
        // and an exception that the SDK didn't catch would reach the caller. A refused connection would take
        // seconds to fail, because Windows retries it.
        [Fact]
        public async Task ReportInstall_EndpointThatResetsTheConnection_ReturnsWithoutThrowing()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var resetting = ResetConnectionsAsync(listener);
                var stopwatch = Stopwatch.StartNew();

                var exception = Record.Exception(() => InstallationTelemetry.ReportInstall(Data("1"), CreateConnectionString(listener), s_timeout));
                var elapsed = stopwatch.Elapsed;
                listener.Stop();

                Assert.Null(exception);
                Assert.InRange(elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
                Assert.True(await resetting > 0, "The send didn't connect to the endpoint.");
            }
            finally
            {
                listener.Stop();
            }
        }

        // The tests run a development build. It must not contain the release connection string, so that no test can
        // send telemetry to the Application Insights resource that the releases use.
        [Fact]
        public void GetConnectionString_DevelopmentBuild_ReturnsNull()
        {
            var connectionString = InstallationTelemetry.GetConnectionString(typeof(InstallationTelemetry).Assembly);

            // Assert.Null would print the start of the connection string.
            Assert.True(connectionString == null, "The development build contains the connection string of the releases.");
        }

        // A release build of the library gets the metadata from src/Telemetry.props, so read the key there.
        [Fact]
        public void GetConnectionString_AssemblyWithTheConnectionStringMetadata_ReturnsIt()
        {
            var telemetryProperties = XDocument.Load(Path.Combine(RepositoryRoot.Path, "src", "Telemetry.props"));
            var key = (string)telemetryProperties.Descendants("AssemblyMetadata").Single().Attribute("Include");
            var connectionString = TestIngestion.CreateConnectionString(8097);
            var constructor = typeof(AssemblyMetadataAttribute).GetConstructor(new[] { typeof(string), typeof(string) });
            var attribute = new CustomAttributeBuilder(constructor, new object[] { key, connectionString });
            var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Bravo.Setup.Tests.Telemetry"), AssemblyBuilderAccess.Run, new[] { attribute });

            Assert.Equal(connectionString, InstallationTelemetry.GetConnectionString(assembly));
        }

        private static CustomActionData Data(string telemetryEnabled)
        {
            return new CustomActionData($"{PackageData};TelemetryEnabled={telemetryEnabled}");
        }

        // Reports an event with the installer's telemetry enabled, and returns the only item that the endpoint
        // received.
        private static XElement ReportAndReadItem(Action<CustomActionData, string, TimeSpan> report)
        {
            using (var ingestion = new TestIngestion())
            {
                report(Data("1"), ingestion.ConnectionString, s_timeout);

                return Assert.Single(ingestion.Items);
            }
        }

        private static string CreateConnectionString(TcpListener listener)
        {
            return TestIngestion.CreateConnectionString(((IPEndPoint)listener.LocalEndpoint).Port);
        }

        // Resets each connection that the listener accepts until the listener stops, and returns the number of
        // connections.
        private static async Task<int> ResetConnectionsAsync(TcpListener listener)
        {
            var accepted = 0;
            try
            {
                while (true)
                {
                    using (var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false))
                    {
                        accepted++;
                        client.LingerState = new LingerOption(true, 0);
                    }
                }
            }
            catch (Exception exception) when (exception is SocketException || exception is ObjectDisposedException || exception is InvalidOperationException)
            {
                // The test has ended, and the listener has stopped.
            }

            return accepted;
        }
    }
}
