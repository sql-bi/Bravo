using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Host.Policies;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Settings;

/// <summary>
/// The user's settings, the policies that override them, and the problem that made Bravo use defaults for some or all
/// of the settings, if any. The web UI saves all of <paramref name="Settings"/>, so a policy's value must never end up
/// in it.
/// </summary>
internal sealed record SettingsResponse(SettingsInfo Settings, PoliciesInfo Policies, ProblemDetails? Problem)
{
    public SettingsResponse(UserSettingsReadResult result, bool telemetryEnabled, ApplicationPolicies policies)
        : this(
            new SettingsInfo(result.Settings, telemetryEnabled),
            new PoliciesInfo(policies),
            result.HasError ? UserSettingsProblem.Create(result.Error) : null)
    {
    }
}
