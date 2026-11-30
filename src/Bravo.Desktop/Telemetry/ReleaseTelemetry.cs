// The library of the installer compiles this file as well, in C# 7.3, which has no file-scoped namespace.
#pragma warning disable IDE0161
namespace Bravo.Desktop.Telemetry
{
    /// <summary>
    /// Where the telemetry of a release goes: the resource of Application Insights that 1.0.x sends to, so that
    /// the telemetry of every version, of the application and of the installer, reaches the same place.
    /// </summary>
    internal static class ReleaseTelemetry
    {
        public const string ConnectionString =
            "InstrumentationKey=47a8970c-6293-408a-9cce-5b7b311574d3;" +
            "IngestionEndpoint=https://centralus-0.in.applicationinsights.azure.com;" +
            "LiveEndpoint=https://centralus.livediagnostics.monitor.azure.com;" +
            "ApplicationId=0eb6a5e4-9bad-40c2-a9a9-b7480397b61b";
    }
}
#pragma warning restore IDE0161
