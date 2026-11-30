using System;
using Bravo.Core.Policies;
using Bravo.Core.Settings;

namespace Bravo.Core.Telemetry;

/// <summary>
/// Whether telemetry is enabled, and whether a policy or the user setting decided it.
/// </summary>
public readonly record struct TelemetryConsent(bool IsGiven, TelemetryConsentSource Source)
{
    /// <summary>
    /// The <c>TelemetryEnabled</c> policy decides when an administrator configured it, whatever the user chose.
    /// Otherwise the user setting decides.
    /// </summary>
    public static TelemetryConsent Of(ApplicationPolicies policies, UserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(policies);
        ArgumentNullException.ThrowIfNull(settings);

        return policies.TelemetryEnabled is { } policy
            ? new TelemetryConsent(policy, TelemetryConsentSource.Policy)
            : new TelemetryConsent(settings.TelemetryEnabled, TelemetryConsentSource.Option);
    }
}
