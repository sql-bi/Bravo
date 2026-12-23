using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Bravo.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bravo.Host.Tests.Settings;

public sealed class SettingsServiceCollectionExtensionsTests
{
    [Fact]
    public void AddSettings_GivesInstallationSettingsToTelemetryConsent()
    {
        var builder = new BravoHostBuilder(TestHostOptions.Create());
        builder.Services.AddSingleton<IInstallationSettings>(new FakeInstallationSettings(telemetryEnabled: false));
        using var host = builder.Build();

        var consent = host.Services.GetRequiredService<TelemetryConsent>();

        Assert.False(consent.IsGranted(ApplicationPolicies.None, UserSettings.Default));
    }
}
