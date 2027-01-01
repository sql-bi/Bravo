using Bravo.Core;
using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace Bravo.Host.Settings;

internal static class SettingsEndpoints
{
    public static void MapSettingsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/settings", GetSettings);
        endpoints.MapPut("/settings", SaveSettings);
    }

    private static Results<Ok<SettingsResponse>, ProblemHttpResult> GetSettings(
        Result<ApplicationPolicies> policies,
        UserSettingsFile settingsFile,
        TelemetryConsent telemetryConsent)
    {
        if (!policies.IsSuccess)
        {
            return policies.Error.ToBadRequest();
        }

        var result = settingsFile.Read();
        var telemetryEnabled = telemetryConsent.GetUserChoice(result.Settings);

        return TypedResults.Ok(new SettingsResponse(result, telemetryEnabled, policies.Value));
    }

    private static Results<NoContent, ProblemHttpResult> SaveSettings(
        SettingsInfo settings,
        UserSettingsFile settingsFile)
    {
        var newSettings = settings.ToUserSettings();

        return settingsFile
            .Update(current => newSettings.WithDateTemplates(current.DateTemplates))
            .ToHttpResult();
    }
}
