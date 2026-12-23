using System;
using Bravo.Platform.Windows.Installation;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Installation;

public sealed class RegistryInstallationSettingsTests : IDisposable
{
    private readonly TemporaryRegistryKey _currentUser = new();
    private readonly TemporaryRegistryKey _localMachine = new();

    public void Dispose()
    {
        _currentUser.Dispose();
        _localMachine.Dispose();
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("0", false)]
    [InlineData("no", false)]
    [InlineData("1", true)]
    public void GetTelemetryEnabled_ReadsChoiceOfInstaller(string choice, bool telemetryEnabled)
    {
        SaveChoice(_currentUser, choice);

        Assert.Equal(telemetryEnabled, GetTelemetryEnabled());
    }

    [Theory]
    [InlineData("1", "1", true)]
    [InlineData("1", "", false)]
    [InlineData("", "1", false)]
    [InlineData("1", null, true)]
    [InlineData("", null, false)]
    [InlineData(null, "1", true)]
    [InlineData(null, "", false)]
    public void GetTelemetryEnabled_ReturnsFalseAfterOneRefusal(
        string? perMachineChoice,
        string? perUserChoice,
        bool telemetryEnabled)
    {
        SaveChoice(_localMachine, perMachineChoice);
        SaveChoice(_currentUser, perUserChoice);

        Assert.Equal(telemetryEnabled, GetTelemetryEnabled());
    }

    [Fact]
    public void GetTelemetryEnabled_ReturnsNullWithoutChoice()
    {
        Assert.Null(GetTelemetryEnabled());

        using var key = _currentUser.Key.CreateSubKey(@"Software\SQLBI\Bravo");

        Assert.Null(GetTelemetryEnabled());
    }

    private static void SaveChoice(TemporaryRegistryKey root, string? choice)
    {
        if (choice is null)
        {
            return;
        }

        using var key = root.Key.CreateSubKey(@"Software\SQLBI\Bravo");
        key.SetValue("applicationTelemetryEnabled", choice);
    }

    private bool? GetTelemetryEnabled()
    {
        return RegistryInstallationSettings.GetTelemetryEnabled(_localMachine.Key, _currentUser.Key);
    }
}
