using System;
using System.IO;
using Bravo.Desktop.Telemetry;
using Xunit;

namespace Bravo.Desktop.Tests.Telemetry;

public sealed class TelemetryOptionsTests
{
    private static readonly DataFolder s_dataFolder = new(@"C:\Tests\Bravo");

    // The connection string is compared but never included in an assertion message, so a failing test does not
    // print it.
    [Fact]
    public void For_ReleaseBuild_SendsToTheResourceOfTheReleases()
    {
        var options = TelemetryOptions.For(BuildIdentity.Release("1.1.0"), s_dataFolder, developmentEndpoint: null);

        Assert.True(options.ConnectionString == ReleaseTelemetry.ConnectionString);
        Assert.DoesNotContain(TelemetryOptions.DevelopmentInstrumentationKey, ReleaseTelemetry.ConnectionString);
    }

    // The JavaScript SDK of the web UI appends its path to the ingestion endpoint as it is written, so a trailing
    // slash would produce a path with two slashes. In the connection strings that the Azure portal shows, the
    // endpoints end with a slash.
    [Fact]
    public void ReleaseConnectionString_EndpointsEndWithoutASlash()
    {
        var fields = ReleaseTelemetry.ConnectionString.Split(';');

        Assert.False(
            Array.Exists(fields, field => field.Contains("Endpoint=", StringComparison.OrdinalIgnoreCase) && field.EndsWith('/')),
            "An endpoint of the connection string of the releases ends with a slash: remove it.");
    }

    // WebView2 sends the telemetry of the web UI to this server through the proxy: the regional ingestion endpoint
    // of the Application Insights resource. The assertion message does not contain the host name, so that the
    // connection string of the release builds never appears in the output of a test.
    [Fact]
    public void For_ReleaseBuild_NamesTheRegionalServerOfTheIngestion()
    {
        var options = TelemetryOptions.For(BuildIdentity.Release("1.1.0"), s_dataFolder, developmentEndpoint: null);

        Assert.True(
            options.IngestionEndpoint is { Scheme: "https" } endpoint &&
                endpoint.Host.EndsWith(".in.applicationinsights.azure.com", StringComparison.Ordinal),
            "The releases do not send to a regional ingestion endpoint over HTTPS.");
    }

    [Fact]
    public void For_DevelopmentBuildWithoutAnEndpoint_SendsNothing()
    {
        var options = TelemetryOptions.For(BuildIdentity.Development("1.1.0"), s_dataFolder, developmentEndpoint: null);

        Assert.Equal((null, null), (options.ConnectionString, options.IngestionEndpoint));
    }

    [Fact]
    public void For_DevelopmentBuildWithAnEndpoint_SendsThereUnderAKeyOfNoResource()
    {
        var options = TelemetryOptions.For(BuildIdentity.Development("1.1.0"), s_dataFolder, "http://127.0.0.1:8097");

        Assert.Equal(
            "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=http://127.0.0.1:8097",
            options.ConnectionString);
        Assert.Equal(new Uri("http://127.0.0.1:8097"), options.IngestionEndpoint);
    }

    [Fact]
    public void For_AnyBuild_KeepsWhatWaitsInTheDataFolder()
    {
        var options = TelemetryOptions.For(BuildIdentity.Development("1.1.0"), s_dataFolder, developmentEndpoint: null);

        Assert.Equal(Path.Combine(s_dataFolder.Path, "Telemetry"), options.StorageFolder);
    }
}
