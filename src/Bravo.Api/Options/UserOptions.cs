using System.Text.Json;
using Bravo.Core.Settings;

namespace Bravo.Api.Options;

/// <summary>
/// The user options, which are the choices that the user makes in the web UI's options dialog.
/// <c>GET /options</c> returns them, and <c>PUT /options</c> replaces all of them. They never include an
/// administrator policy. <c>GET /policies</c> returns the policies, and a configured policy takes precedence over
/// the option with the same name.
/// </summary>
public sealed record UserOptions
{
    /// <summary>
    /// The application's color theme.
    /// </summary>
    public required Theme Theme { get; init; }

    /// <summary>
    /// <see langword="true"/> if the user allows the application to send telemetry.
    /// </summary>
    public required bool TelemetryEnabled { get; init; }

    /// <summary>
    /// <see langword="true"/> to enable custom date templates in Manage Dates.
    /// </summary>
    public required bool CustomTemplatesEnabled { get; init; }

    /// <summary>
    /// <see langword="true"/> to check for a newer release automatically. If <see langword="false"/>, the web UI
    /// checks only when the user asks.
    /// </summary>
    public required bool UpdateCheckEnabled { get; init; }

    /// <summary>
    /// <see langword="true"/> to sign in with the default browser; <see langword="false"/> to sign in with the
    /// Windows sign-in window, or with the default browser where Windows can't show it.
    /// </summary>
    public required bool UseSystemBrowserForAuthentication { get; init; }

    /// <summary>
    /// The amount of detail that the web UI's diagnostics pane shows.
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
