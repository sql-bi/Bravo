namespace Bravo.Core.Telemetry;

/// <summary>
/// Provides the choices that the user made in Bravo's installer.
/// </summary>
internal interface IInstallationSettings
{
    /// <summary>
    /// Returns the user's choice about telemetry, or <see langword="null"/> if the installer didn't save one.
    /// </summary>
    bool? GetTelemetryEnabled();
}
