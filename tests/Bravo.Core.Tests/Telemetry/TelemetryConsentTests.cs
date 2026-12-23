using Bravo.Core.Policies;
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
    public void IsGranted_FollowsPolicyWhateverUserAndInstallerChose(bool telemetryEnabled)
    {
        var consent = new TelemetryConsent(new FakeInstallationSettings(!telemetryEnabled));
        var policies = new ApplicationPolicies
        {
            TelemetryEnabled = telemetryEnabled,
        };
        var settings = new UserSettings
        {
            TelemetryEnabled = !telemetryEnabled,
        };

        Assert.Equal(telemetryEnabled, consent.IsGranted(policies, settings));
        Assert.Equal(telemetryEnabled, consent.IsGranted(policies, UserSettings.Default));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IsGranted_FollowsUserWithoutPolicy(bool telemetryEnabled)
    {
        var consent = new TelemetryConsent(new NullInstallationSettings());
        var settings = new UserSettings
        {
            TelemetryEnabled = telemetryEnabled,
        };

        Assert.Equal(telemetryEnabled, consent.IsGranted(ApplicationPolicies.None, settings));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GetUserChoice_ReturnsChoiceOfUserWithoutReadingInstallationSettings(bool telemetryEnabled)
    {
        var installationSettings = new FakeInstallationSettings(!telemetryEnabled);
        var consent = new TelemetryConsent(installationSettings);
        var settings = new UserSettings
        {
            TelemetryEnabled = telemetryEnabled,
        };

        Assert.Equal(telemetryEnabled, consent.GetUserChoice(settings));
        Assert.False(installationSettings.WasRead);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(null, true)]
    public void GetUserChoice_FollowsInstallerUntilUserChooses(bool? installerChoice, bool telemetryEnabled)
    {
        var consent = new TelemetryConsent(new FakeInstallationSettings(installerChoice));

        Assert.Equal(telemetryEnabled, consent.GetUserChoice(UserSettings.Default));
    }
}
