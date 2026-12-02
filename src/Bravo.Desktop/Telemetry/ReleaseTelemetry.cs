// Bravo.Setup, the custom action library of the installer, also compiles this file, as C# 7.3, which has no
// file-scoped namespaces.
#pragma warning disable IDE0161
namespace Bravo.Desktop.Telemetry
{
    /// <summary>
    /// The Application Insights connection string of the release builds, for the application and for the
    /// installer.
    /// </summary>
    /// <remarks>
    /// It names the resource that 1.0.x sends to, so the telemetry of all versions is in one resource.
    /// </remarks>
    internal static class ReleaseTelemetry
    {
        // The connection string has the regional ingestion endpoint of the resource, which removes the dependency
        // on the global ingestion endpoints (https://learn.microsoft.com/azure/azure-monitor/app/connection-strings).
        // Microsoft has deprecated the global endpoints. 1.0.x sends to one of them, dc.services.visualstudio.com:
        // a firewall that allows only that host blocks the telemetry of this version. The hosts to allow are at
        // https://learn.microsoft.com/azure/azure-monitor/fundamentals/azure-monitor-network-access#outbound-traffic.
        //
        // No endpoint ends with a slash: the JavaScript SDK of the web UI appends "/v2/track" to the ingestion
        // endpoint as it is written. A connection string copied from Azure can end its endpoints with a slash,
        // which must be removed: TelemetryOptionsTests.ReleaseConnectionString_EndpointsEndWithoutASlash checks it.
        public const string ConnectionString =
            "InstrumentationKey=47a8970c-6293-408a-9cce-5b7b311574d3;" +
            "IngestionEndpoint=https://centralus-0.in.applicationinsights.azure.com;" +
            "LiveEndpoint=https://centralus.livediagnostics.monitor.azure.com;" +
            "ApplicationId=0eb6a5e4-9bad-40c2-a9a9-b7480397b61b";
    }
}
#pragma warning restore IDE0161
