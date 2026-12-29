using System;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Xml.Linq;
using Bravo.Core.Policies;
using Bravo.Platform.Windows.Policies;
using Microsoft.Win32;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Policies;

public sealed class RegistryPolicyReaderTests : IDisposable
{
    // Companies depend on this key and on the names below, so the tests don't take them from the code.
    private const string KeyPath = @"Software\Policies\SQLBI\Bravo\OptionSettings";

    private readonly TemporaryRegistryKey _currentUser = new();
    private readonly TemporaryRegistryKey _localMachine = new();

    public static TheoryData<string> PolicyNames =>
    [
        "TelemetryEnabled",
        "UpdateCheckEnabled",
        "UseSystemBrowserForAuthentication",
        "BuiltInTemplatesEnabled",
        "CustomTemplatesEnabled",
    ];

    public void Dispose()
    {
        _currentUser.Dispose();
        _localMachine.Dispose();
    }

    [Theory]
    [MemberData(nameof(PolicyNames))]
    public void Read_ReturnsPolicyOfComputerOrUser(string name)
    {
        foreach (var root in new[] { _localMachine, _currentUser })
        {
            SetPolicy(root, name, 0);
            Assert.Equal(CreatePolicies(name, false), ReadPolicies());

            SetPolicy(root, name, 1);
            Assert.Equal(CreatePolicies(name, true), ReadPolicies());

            root.Key.DeleteSubKeyTree(KeyPath);
            Assert.Equal(ApplicationPolicies.None, ReadPolicies());
        }
    }

    [Theory]
    [InlineData(0, 1, false)]
    [InlineData(1, 0, true)]
    public void Read_PrefersPolicyOfComputer(int computerValue, int userValue, bool telemetryEnabled)
    {
        SetPolicy(_localMachine, "TelemetryEnabled", computerValue);
        SetPolicy(_currentUser, "TelemetryEnabled", userValue);
        SetPolicy(_currentUser, "UpdateCheckEnabled", userValue);

        var policies = ReadPolicies();

        Assert.Equal(telemetryEnabled, policies.TelemetryEnabled);
        // The computer doesn't set this one, so the user's still counts.
        Assert.Equal(!telemetryEnabled, policies.UpdateCheckEnabled);
    }

    [Theory]
    [InlineData(RegistryValueKind.DWord, 2)]
    [InlineData(RegistryValueKind.DWord, -1)]
    [InlineData(RegistryValueKind.QWord, 1L)]
    [InlineData(RegistryValueKind.String, "1")]
    [InlineData(RegistryValueKind.Binary, new byte[] { 1, 0, 0, 0 })]
    public void Read_IgnoresInvalidValue(RegistryValueKind kind, object value)
    {
        SetPolicy(_localMachine, "TelemetryEnabled", value, kind);
        Assert.Null(ReadPolicies().TelemetryEnabled);

        SetPolicy(_currentUser, "TelemetryEnabled", 0);
        Assert.False(ReadPolicies().TelemetryEnabled);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Read_ReturnsErrorForKeyThatCannotBeRead(bool isComputerKey)
    {
        // The other key holds a valid policy, which must not hide the error.
        SetPolicy(isComputerKey ? _currentUser : _localMachine, "TelemetryEnabled", 0);
        using var unreadableKey = new UnreadableKey(isComputerKey ? _localMachine : _currentUser);

        var result = RegistryPolicyReader.Read(_localMachine.Key, _currentUser.Key);

        Assert.False(result.IsSuccess);
        Assert.Equal("policies/read-failed", result.Error.Code);
        Assert.IsType<SecurityException>(result.Error.Exception);
    }

    [Fact]
    public void PolicyTemplate_MatchesKeyNamesAndValues()
    {
        var template = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "bravo.admx"));
        var policies = template.Descendants("policy").ToList();

        Assert.Equal(
            PolicyNames.Select(row => row.Data).Order(),
            policies.Select(policy => (string)policy.Attribute("valueName")!).Order());
        Assert.All(policies, policy =>
        {
            Assert.Equal(KeyPath, (string?)policy.Attribute("key"));
            // The policy can be set for the computer and for the user.
            Assert.Equal("Both", (string?)policy.Attribute("class"));
            Assert.Equal(1, GetValue(policy, "enabledValue"));
            Assert.Equal(0, GetValue(policy, "disabledValue"));
        });

        static int GetValue(XElement policy, string state)
        {
            return (int)policy.Element(state)!.Element("decimal")!.Attribute("value")!;
        }
    }

    private static ApplicationPolicies CreatePolicies(string name, bool value)
    {
        return name switch
        {
            "TelemetryEnabled" => new() { TelemetryEnabled = value },
            "UpdateCheckEnabled" => new() { UpdateCheckEnabled = value },
            "UseSystemBrowserForAuthentication" => new() { UseSystemBrowserForAuthentication = value },
            "BuiltInTemplatesEnabled" => new() { BuiltInTemplatesEnabled = value },
            "CustomTemplatesEnabled" => new() { CustomTemplatesEnabled = value },
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        };
    }

    private static void SetPolicy(
        TemporaryRegistryKey root,
        string name,
        object value,
        RegistryValueKind kind = RegistryValueKind.DWord)
    {
        using var key = root.Key.CreateSubKey(KeyPath);
        key.SetValue(name, value, kind);
    }

    private ApplicationPolicies ReadPolicies()
    {
        var result = RegistryPolicyReader.Read(_localMachine.Key, _currentUser.Key);
        Assert.True(result.IsSuccess);

        return result.Value;
    }

    /// <summary>
    /// Takes away the user's right to read the policy key until the test ends. The key can't be deleted
    /// without that right.
    /// </summary>
    private sealed class UnreadableKey : IDisposable
    {
        private readonly RegistryKey _root;
        private readonly RegistryAccessRule _rule = new(
            WindowsIdentity.GetCurrent().User!,
            RegistryRights.QueryValues | RegistryRights.EnumerateSubKeys,
            AccessControlType.Deny);

        public UnreadableKey(TemporaryRegistryKey root)
        {
            _root = root.Key;
            _root.CreateSubKey(KeyPath).Dispose();
            ChangeSecurity(security => security.AddAccessRule(_rule));
        }

        public void Dispose()
        {
            ChangeSecurity(security => security.RemoveAccessRule(_rule));
        }

        private void ChangeSecurity(Action<RegistrySecurity> change)
        {
            using var key = _root.OpenSubKey(
                KeyPath,
                RegistryKeyPermissionCheck.ReadWriteSubTree,
                RegistryRights.ChangePermissions | RegistryRights.ReadPermissions)!;
            var security = key.GetAccessControl();
            change(security);
            key.SetAccessControl(security);
        }
    }
}
