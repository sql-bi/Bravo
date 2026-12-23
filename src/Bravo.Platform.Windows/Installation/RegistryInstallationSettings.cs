using System.Globalization;
using Bravo.Core.Telemetry;
using Microsoft.Win32;

namespace Bravo.Platform.Windows.Installation;

/// <summary>
/// Reads the choices that Bravo's installer saved in the registry.
/// </summary>
internal sealed class RegistryInstallationSettings : IInstallationSettings
{
    public bool? GetTelemetryEnabled()
    {
        var perMachine = GetTelemetryEnabled(Registry.LocalMachine);
        var perUser = GetTelemetryEnabled(Registry.CurrentUser);

        // If Bravo was installed both ways, one refusal is enough.
        return perMachine is false ? false : perUser ?? perMachine;
    }

    internal static bool? GetTelemetryEnabled(RegistryKey root)
    {
        using var key = root.OpenSubKey(@"Software\SQLBI\Bravo");
        if (key?.GetValue("applicationTelemetryEnabled") is not string choice)
        {
            return null;
        }

        // The installer writes "1" if telemetry is on and an empty string if it's off. Bravo 1.x also treats "0" and
        // anything that isn't a number as off.
        return int.TryParse(choice, CultureInfo.InvariantCulture, out var number) && number != 0;
    }
}
