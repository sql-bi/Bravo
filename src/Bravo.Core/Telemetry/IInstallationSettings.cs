namespace Bravo.Core.Telemetry;

/// <summary>
/// The choices that the user made in Bravo's installer.
/// </summary>
internal interface IInstallationSettings
{
    /// <returns><see langword="null"/> if the installer didn't save a choice.</returns>
    bool? GetTelemetryEnabled();
}
