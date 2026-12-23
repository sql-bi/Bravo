namespace Bravo.Core.Telemetry;

/// <summary>
/// Holds no choice. Use it where Bravo runs without having been installed, such as on Linux and in tests.
/// </summary>
internal sealed class NullInstallationSettings : IInstallationSettings
{
    public bool? GetTelemetryEnabled()
    {
        return null;
    }
}
