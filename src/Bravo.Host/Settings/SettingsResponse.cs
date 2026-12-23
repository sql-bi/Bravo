using Bravo.Core.Settings;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Settings;

/// <summary>
/// The user's settings, and the problem that made Bravo use defaults for some or all of them, if any.
/// </summary>
internal sealed record SettingsResponse(SettingsInfo Settings, ProblemDetails? Problem)
{
    public SettingsResponse(UserSettingsReadResult result, bool telemetryEnabled)
        : this(
            new SettingsInfo(result.Settings, telemetryEnabled),
            result.HasError ? UserSettingsProblem.Create(result.Error) : null)
    {
    }
}
