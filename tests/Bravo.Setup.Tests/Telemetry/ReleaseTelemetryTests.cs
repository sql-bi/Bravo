using System;
using Bravo.Desktop.Telemetry;
using Microsoft.ApplicationInsights.Channel;
using Microsoft.ApplicationInsights.Extensibility;
using Xunit;

namespace Bravo.Setup.Tests.Telemetry
{
    /// <summary>
    /// The connection string of the releases, as the library gets it: from the file of the application that it
    /// compiles, read by the SDK on .NET Framework.
    /// </summary>
    public sealed class ReleaseTelemetryTests
    {
        // Every action that reports would fail on a connection string that the SDK cannot read. The values are not
        // printed: the connection string of the releases goes into no output of a test.
        [Fact]
        public void ConnectionString_IsAKeyAndAnEndpointOverHttps()
        {
            using (var channel = new InMemoryChannel())
            using (var configuration = new TelemetryConfiguration { ConnectionString = ReleaseTelemetry.ConnectionString, TelemetryChannel = channel })
            {
                Assert.True(Guid.TryParse(configuration.InstrumentationKey, out _), "The instrumentation key of the releases is not a GUID.");
                Assert.True(new Uri(channel.EndpointAddress).Scheme == Uri.UriSchemeHttps, "The releases do not send over HTTPS.");
            }
        }
    }
}
