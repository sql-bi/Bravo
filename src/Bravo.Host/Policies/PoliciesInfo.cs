using Bravo.Core.Policies;

namespace Bravo.Host.Policies;

/// <summary>
/// The group policies that are set. The web UI matches a policy to an option by name, so keep the names the same as in
/// <see cref="Settings.SettingsInfo"/>.
/// </summary>
internal sealed record PoliciesInfo(
    bool? TelemetryEnabled,
    bool? UpdateCheckEnabled,
    bool? UseSystemBrowserForAuthentication,
    bool? CustomTemplatesEnabled)
{
    public PoliciesInfo(ApplicationPolicies policies)
        : this(
            policies.TelemetryEnabled,
            policies.UpdateCheckEnabled,
            policies.UseSystemBrowserForAuthentication,
            policies.CustomTemplatesEnabled)
    {
    }
}
