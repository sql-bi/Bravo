using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Bravo.Core.Settings;

namespace Bravo.Host.Settings;

[method: JsonConstructor]
internal sealed record SettingsInfo(
    bool TelemetryEnabled,
    DiagnosticLevel DiagnosticLevel,
    bool UpdateCheckEnabled,
    Theme Theme,
    ProxyInfo Proxy,
    bool UseSystemBrowserForAuthentication,
    bool CustomTemplatesEnabled,
    JsonObject? CustomOptions = null)
{
    public SettingsInfo(UserSettings settings, bool telemetryEnabled)
        : this(
            telemetryEnabled,
            settings.DiagnosticLevel,
            settings.UpdateCheckEnabled,
            settings.Theme,
            new ProxyInfo(settings.Proxy),
            settings.UseSystemBrowserForAuthentication,
            settings.CustomTemplatesEnabled,
            settings.WithDateTemplates(null).CustomOptions)
    {
    }

    public UserSettings ToUserSettings()
    {
        return new UserSettings
        {
            TelemetryEnabled = TelemetryEnabled,
            DiagnosticLevel = DiagnosticLevel,
            UpdateCheckEnabled = UpdateCheckEnabled,
            Theme = Theme,
            Proxy = Proxy.ToProxySettings(),
            UseSystemBrowserForAuthentication = UseSystemBrowserForAuthentication,
            CustomTemplatesEnabled = CustomTemplatesEnabled,
            CustomOptions = CustomOptions,
        };
    }
}
