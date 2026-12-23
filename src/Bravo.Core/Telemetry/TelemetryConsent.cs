using Bravo.Core.Settings;

namespace Bravo.Core.Telemetry;

/// <summary>
/// Decides whether Bravo can send telemetry. The installer's choice counts only until the user makes one in Bravo.
/// </summary>
internal sealed class TelemetryConsent(IInstallationSettings? installationSettings = null)
{
    private readonly IInstallationSettings? _installationSettings = installationSettings;

    public bool IsGranted(UserSettings settings)
    {
        return settings.TelemetryEnabled ?? _installationSettings?.GetTelemetryEnabled() ?? true;
    }
}
