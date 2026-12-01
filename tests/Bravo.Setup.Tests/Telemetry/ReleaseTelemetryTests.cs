using System;
using Bravo.Desktop.Telemetry;
using Microsoft.ApplicationInsights.Channel;
using Microsoft.ApplicationInsights.Extensibility;
using Xunit;

namespace Bravo.Setup.Tests.Telemetry
{
    /// <summary>
    /// Tests the Application Insights connection string of the release builds as the custom action library gets
    /// it: from the source file of the application that the library also compiles, parsed by the Application
    /// Insights SDK on .NET Framework.
    /// </summary>
    public sealed class ReleaseTelemetryTests
    {
        // Every custom action that reports telemetry would fail with a connection string that the SDK cannot parse.
        // The assertion messages do not contain the values, so that the connection string of the release builds
        // never appears in the output of a test.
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
