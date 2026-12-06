using System;
using Bravo.Platform.Windows.Tests;
using Microsoft.Win32;
using Xunit;

namespace Bravo.Desktop.Tests;

/// <summary>
/// Tests the registry value that hides the version in the main form title, in a key that belongs to the
/// test. No test reads the installed application's key.
/// </summary>
public sealed class MainFormOptionsTests : IDisposable
{
    private const string SubKeyName = "Bravo";
    private const string ValueName = "applicationTitleVersionHidden";

    private readonly TemporaryRegistryKey _registry = new();

    public void Dispose()
    {
        _registry.Dispose();
    }

    [Fact]
    public void ReadShowVersion_ValueIsOne_ReturnsFalse()
    {
        _registry.SetValue(SubKeyName, ValueName, 1, RegistryValueKind.DWord);

        Assert.False(ReadShowVersion());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-1)]
    public void ReadShowVersion_AnyOtherNumber_ReturnsTrue(int value)
    {
        _registry.SetValue(SubKeyName, ValueName, value, RegistryValueKind.DWord);

        Assert.True(ReadShowVersion());
    }

    // Every released version reads only a REG_DWORD value, so the string "1" and a REG_QWORD value don't hide
    // the version.
    [Theory]
    [InlineData("1", RegistryValueKind.String)]
    [InlineData(1L, RegistryValueKind.QWord)]
    public void ReadShowVersion_ValueOfAnotherType_ReturnsTrue(object value, RegistryValueKind kind)
    {
        _registry.SetValue(SubKeyName, ValueName, value, kind);

        Assert.True(ReadShowVersion());
    }

    [Fact]
    public void ReadShowVersion_NoKeyOrNoValue_ReturnsTrue()
    {
        Assert.True(ReadShowVersion());

        _registry.SetValue(SubKeyName, "installFolder", @"C:\Program Files\Bravo", RegistryValueKind.String);

        Assert.True(ReadShowVersion());
    }

    private bool ReadShowVersion()
    {
        return MainFormServiceCollectionExtensions.ReadShowVersion(_registry.GetSubKeyName(SubKeyName));
    }
}
