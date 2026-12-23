using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.Telemetry;

public sealed class TelemetryConsentTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IsGranted_ReturnsChoiceOfUserWithoutReadingInstallationSettings(bool telemetryEnabled)
    {
        var installationSettings = new FakeInstallationSettings(!telemetryEnabled);
        var consent = new TelemetryConsent(installationSettings);
        var settings = new UserSettings
        {
            TelemetryEnabled = telemetryEnabled,
        };

        Assert.Equal(telemetryEnabled, consent.IsGranted(settings));
        Assert.False(installationSettings.WasRead);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(null, true)]
    public void IsGranted_FollowsInstallerUntilUserChooses(bool? installerChoice, bool isGranted)
    {
        var consent = new TelemetryConsent(new FakeInstallationSettings(installerChoice));

        Assert.Equal(isGranted, consent.IsGranted(UserSettings.Default));
    }
}
