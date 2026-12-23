using Bravo.Core;
using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Bravo.Host.Diagnostics;
using Bravo.Host.Policies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Settings;

internal static class SettingsEndpoints
{
    public static IEndpointConventionBuilder MapSettingsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var settings = endpoints.MapGroup("/settings");
        settings.MapGet("", GetSettings);
        settings.MapPut("", SaveSettings);

        return settings;
    }

    private static Results<Ok<SettingsResponse>, ProblemHttpResult> GetSettings(
        Result<ApplicationPolicies, PolicyException> policies,
        UserSettingsFile settingsFile,
        TelemetryConsent telemetryConsent)
    {
        if (!policies.IsSuccess)
        {
            return PolicyProblem.Create(policies.Error).ToBadRequest();
        }

        var result = settingsFile.Read();
        var telemetryEnabled = telemetryConsent.GetUserChoice(result.Settings);

        return TypedResults.Ok(new SettingsResponse(result, telemetryEnabled, policies.Value));
    }

    private static Results<NoContent, ProblemHttpResult> SaveSettings(
        SettingsInfo settings,
        UserSettingsFile settingsFile)
    {
        var result = settingsFile.Save(settings.ToUserSettings());

        return result.IsSuccess
            ? TypedResults.NoContent()
            : UserSettingsProblem.Create(result.Error).ToBadRequest();
    }
}
