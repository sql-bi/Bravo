using Bravo.Core.Telemetry;
using Xunit;

namespace Bravo.Core.Tests.Telemetry;

public sealed class TelemetryOptionsTests
{
    [Fact]
    public void ConnectionString_Default_IsNull()
    {
        var options = new TelemetryOptions();

        Assert.Null(options.ConnectionString);
    }

    // The instrumentation key belongs to no Application Insights resource.
    [Fact]
    public void CreateDevelopmentConnectionString_Endpoint_HasThatEndpointAndAKeyOfAllZeros()
    {
        var connectionString = TelemetryOptions.CreateDevelopmentConnectionString("http://127.0.0.1:8097");

        Assert.Equal(
            "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=http://127.0.0.1:8097",
            connectionString);
    }
}
