using System.Text.Json;
using Bravo.Core.Settings;

namespace Bravo.Api.Options;

// Public, like every type that the API sends or receives: validation and the OpenAPI descriptions are generated
// only for public types.
/// <summary>
/// The user options: what the user chooses in the options dialog of the web UI. <c>GET /options</c> returns them
/// and <c>PUT /options</c> replaces all of them. They never include an administrator policy: <c>GET /policies</c>
/// returns the policies, and a configured policy overrides the option of the same name.
/// </summary>
public sealed record UserOptions
{
    /// <summary>
    /// The color theme of the application.
    /// </summary>
    public required Theme Theme { get; init; }

    /// <summary>
    /// <see langword="true"/> if the user allows the application to send telemetry.
    /// </summary>
    public required bool TelemetryEnabled { get; init; }

    /// <summary>
    /// <see langword="true"/> to enable the custom date templates in Manage Dates.
    /// </summary>
    public required bool CustomTemplatesEnabled { get; init; }

    /// <summary>
    /// <see langword="true"/> to check for a newer release automatically. With <see langword="false"/> the web UI
    /// checks only when the user asks.
    /// </summary>
    public required bool UpdateCheckEnabled { get; init; }

    /// <summary>
    /// <see langword="true"/> to sign in with the default browser, <see langword="false"/> to sign in with an
    /// embedded web browser.
    /// </summary>
    public required bool UseSystemBrowserForAuthentication { get; init; }

    /// <summary>
    /// How much the diagnostics pane of the web UI shows.
    /// </summary>
    public required DiagnosticLevel DiagnosticLevel { get; init; }

    /// <summary>
    /// The proxy options.
    /// </summary>
    public required ProxyOptions Proxy { get; init; }

    /// <summary>
    /// The options that only the web UI reads. The host stores this JSON value and returns it unchanged.
    /// </summary>
    public JsonElement? CustomOptions { get; init; }

    internal static UserOptions FromSettings(UserSettings settings)
    {
        return new UserOptions
        {
            Theme = settings.Theme,
            TelemetryEnabled = settings.TelemetryEnabled,
            CustomTemplatesEnabled = settings.CustomTemplatesEnabled,
            UpdateCheckEnabled = settings.UpdateCheckEnabled,
            UseSystemBrowserForAuthentication = settings.UseSystemBrowserForAuthentication,
            DiagnosticLevel = settings.DiagnosticLevel,
            Proxy = ProxyOptions.FromSettings(settings.Proxy),
            CustomOptions = settings.CustomOptions,
        };
    }

    internal UserSettings ToSettings()
    {
        return new UserSettings
        {
            Theme = Theme,
            TelemetryEnabled = TelemetryEnabled,
            CustomTemplatesEnabled = CustomTemplatesEnabled,
            UpdateCheckEnabled = UpdateCheckEnabled,
            UseSystemBrowserForAuthentication = UseSystemBrowserForAuthentication,
            DiagnosticLevel = DiagnosticLevel,
            Proxy = Proxy.ToSettings(),
            CustomOptions = CustomOptions,
        };
    }
}
