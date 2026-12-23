using Bravo.Core.Telemetry;

namespace Bravo.Tests.Shared;

internal sealed class FakeInstallationSettings(bool? telemetryEnabled) : IInstallationSettings
{
    private readonly bool? _telemetryEnabled = telemetryEnabled;

    public bool WasRead { get; private set; }

    public bool? GetTelemetryEnabled()
    {
        WasRead = true;

        return _telemetryEnabled;
    }
}
