using System;
using Bravo.Platform.Windows.Installation;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Installation;

public sealed class RegistryInstallationSettingsTests : IDisposable
{
    private readonly TemporaryRegistryKey _root = new();

    public void Dispose()
    {
        _root.Dispose();
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("0", false)]
    [InlineData("no", false)]
    [InlineData("1", true)]
    public void GetTelemetryEnabled_ReadsChoiceOfInstaller(string choice, bool telemetryEnabled)
    {
        using (var key = _root.Key.CreateSubKey(@"Software\SQLBI\Bravo"))
        {
            key.SetValue("applicationTelemetryEnabled", choice);
        }

        Assert.Equal(telemetryEnabled, RegistryInstallationSettings.GetTelemetryEnabled(_root.Key));
    }

    [Fact]
    public void GetTelemetryEnabled_ReturnsNullWithoutChoice()
    {
        Assert.Null(RegistryInstallationSettings.GetTelemetryEnabled(_root.Key));

        using var key = _root.Key.CreateSubKey(@"Software\SQLBI\Bravo");

        Assert.Null(RegistryInstallationSettings.GetTelemetryEnabled(_root.Key));
    }
}
