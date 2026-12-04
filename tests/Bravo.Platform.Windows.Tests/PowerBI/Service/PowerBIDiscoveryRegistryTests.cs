using System;
using Bravo.Core.Errors;
using Bravo.Platform.Windows.PowerBI.Service;
using Microsoft.Win32;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service;

// The tests give the reader their own keys under HKEY_CURRENT_USER instead of the two registry views of
// HKEY_LOCAL_MACHINE. No test reads or writes the machine's Power BI keys.
public sealed class PowerBIDiscoveryRegistryTests : IDisposable
{
    private const string ValueName = "PowerBIDiscoveryUrl";
    private const string KeyName = @"SOFTWARE\Microsoft\Microsoft Power BI";
    private const string PolicyKeyName = @"SOFTWARE\Policies\Microsoft\Microsoft Power BI";

    private readonly TemporaryRegistryKey _registry = new();

    public void Dispose()
    {
        _registry.Dispose();
    }

    [Fact]
    public void ReadAddress_NoValue_ReturnsNull()
    {
        Assert.Null(ReadAddress("first", "second"));
    }

    [Fact]
    public void ReadAddress_ValueInPowerBIKey_ReturnsIt()
    {
        SetAddress("first", KeyName, "https://api.powerbigov.us");

        Assert.Equal("https://api.powerbigov.us", ReadAddress("first", "second"));
    }

    [Fact]
    public void ReadAddress_ValueInPolicyKey_OverridesPowerBIKey()
    {
        SetAddress("first", KeyName, "https://api.powerbigov.us");
        SetAddress("first", PolicyKeyName, "https://api.high.powerbigov.us");

        Assert.Equal("https://api.high.powerbigov.us", ReadAddress("first", "second"));
    }

    [Fact]
    public void ReadAddress_ValuesInBothViews_ReturnsFirstViewValue()
    {
        SetAddress("first", KeyName, "https://api.powerbigov.us");
        SetAddress("second", PolicyKeyName, "https://api.high.powerbigov.us");

        Assert.Equal("https://api.powerbigov.us", ReadAddress("first", "second"));
    }

    [Fact]
    public void ReadAddress_ValueOnlyInSecondView_ReturnsIt()
    {
        SetAddress("second", KeyName, "https://api.powerbigov.us");

        Assert.Equal("https://api.powerbigov.us", ReadAddress("first", "second"));
    }

    [Fact]
    public void ReadAddress_EmptyOrNonStringValue_ReturnsNull()
    {
        SetAddress("first", PolicyKeyName, string.Empty);
        _registry.SetValue($@"first\{KeyName}", ValueName, 1, RegistryValueKind.DWord);

        Assert.Null(ReadAddress("first", "second"));
    }

    // A value that can't be read must not count as missing: the request would go to the commercial cloud.
    [Fact]
    public void ReadAddress_UnreadableKey_ThrowsServiceRequestFailed()
    {
        _registry.DenyReading($@"first\{PolicyKeyName}");

        var exception = Assert.Throws<BravoException>(() => ReadAddress("first", "second"));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
    }

    private void SetAddress(string view, string keyName, string address)
    {
        _registry.SetValue($@"{view}\{keyName}", ValueName, address, RegistryValueKind.String);
    }

    private string? ReadAddress(string firstView, string secondView)
    {
        using var first = Registry.CurrentUser.CreateSubKey($@"{_registry.Name}\{firstView}");
        using var second = Registry.CurrentUser.CreateSubKey($@"{_registry.Name}\{secondView}");

        return PowerBIDiscoveryRegistry.ReadAddress([first, second]);
    }
}
