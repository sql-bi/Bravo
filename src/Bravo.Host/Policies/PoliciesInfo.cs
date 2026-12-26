using Bravo.Core.Policies;

namespace Bravo.Host.Policies;

/// <summary>
/// Represents the group policies that the web UI receives. It matches each policy to an option by name, so use the same
/// names as in <see cref="Settings.SettingsInfo"/>.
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
