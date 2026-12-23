using Bravo.Core.Policies;
using Bravo.Core.Settings;

namespace Bravo.Core.Telemetry;

/// <summary>
/// Decides whether Bravo can send telemetry. The installer's choice counts only until the user makes one in Bravo.
/// </summary>
internal sealed class TelemetryConsent(IInstallationSettings installationSettings)
{
    private readonly IInstallationSettings _installationSettings = installationSettings;

    public bool IsGranted(ApplicationPolicies policies, UserSettings settings)
    {
        return policies.TelemetryEnabled ?? GetUserChoice(settings);
    }

    /// <summary>
    /// Returns the choice that the user made in Bravo or in its installer, or <see langword="true"/> if they never made
    /// one. It ignores the group policy, because this value is saved in the user's settings.
    /// </summary>
    public bool GetUserChoice(UserSettings settings)
    {
        return settings.TelemetryEnabled ?? _installationSettings.GetTelemetryEnabled() ?? true;
    }
}
