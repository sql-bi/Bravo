namespace Bravo.Core.Telemetry;

/// <summary>
/// An implementation of <see cref="IInstallationSettings"/> that holds no choice. Use it where Bravo isn't installed,
/// such as on Linux and in tests.
/// </summary>
internal sealed class NullInstallationSettings : IInstallationSettings
{
    public bool? GetTelemetryEnabled()
    {
        return null;
    }
}
