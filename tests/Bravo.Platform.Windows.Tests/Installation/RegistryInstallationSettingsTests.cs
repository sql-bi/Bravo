using System;
using System.IO;
using Bravo.Platform.Windows.Installation;
using Microsoft.Win32;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Installation;

public sealed class RegistryInstallationSettingsTests : IDisposable
{
    private readonly RegistryKey _root;
    private readonly string _rootPath = @"Software\Bravo.Tests-" + Path.GetRandomFileName();

    public RegistryInstallationSettingsTests()
    {
        _root = Registry.CurrentUser.CreateSubKey(_rootPath);
    }

    public void Dispose()
    {
        _root.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_rootPath);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("0", false)]
    [InlineData("no", false)]
    [InlineData("1", true)]
    public void GetTelemetryEnabled_ReadsChoiceOfInstaller(string choice, bool telemetryEnabled)
    {
        using (var key = _root.CreateSubKey(@"Software\SQLBI\Bravo"))
        {
            key.SetValue("applicationTelemetryEnabled", choice);
        }

        Assert.Equal(telemetryEnabled, RegistryInstallationSettings.GetTelemetryEnabled(_root));
    }

    [Fact]
    public void GetTelemetryEnabled_ReturnsNullWithoutChoice()
    {
        Assert.Null(RegistryInstallationSettings.GetTelemetryEnabled(_root));

        using var key = _root.CreateSubKey(@"Software\SQLBI\Bravo");

        Assert.Null(RegistryInstallationSettings.GetTelemetryEnabled(_root));
    }
}
