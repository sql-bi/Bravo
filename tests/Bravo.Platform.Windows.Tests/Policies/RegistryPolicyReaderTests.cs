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

    [Fact]
    public void Read_ReturnsFolderOfOrganizationTemplates()
    {
        const string Name = "CustomTemplatesOrganizationRepositoryPath";
        Assert.Null(ReadPolicies().CustomTemplatesOrganizationRepositoryPath);

        SetPolicy(_currentUser, Name, @"\\user\templates", RegistryValueKind.String);
        Assert.Equal(@"\\user\templates", ReadPolicies().CustomTemplatesOrganizationRepositoryPath);

        SetPolicy(_localMachine, Name, @"\\computer\%USERNAME%", RegistryValueKind.String);
        Assert.Equal(@"\\computer\%USERNAME%", ReadPolicies().CustomTemplatesOrganizationRepositoryPath);

        // Bravo 1.x ignored this type.
        SetPolicy(_localMachine, Name, @"\\computer\%USERNAME%", RegistryValueKind.ExpandString);
        var expectedPath = $@"\\computer\{Environment.UserName}";
        Assert.Equal(expectedPath, ReadPolicies().CustomTemplatesOrganizationRepositoryPath, ignoreCase: true);

        // As in Bravo 1.x, the computer's policy takes precedence even if its value is empty.
        SetPolicy(_localMachine, Name, "", RegistryValueKind.String);
        Assert.Null(ReadPolicies().CustomTemplatesOrganizationRepositoryPath);
    }

    [Theory]
    [InlineData(RegistryValueKind.DWord, 1)]
    [InlineData(RegistryValueKind.String, " ")]
    [InlineData(RegistryValueKind.MultiString, new[] { @"\\computer\templates" })]
    public void Read_IgnoresInvalidFolder(RegistryValueKind kind, object value)
    {
        SetPolicy(_localMachine, "CustomTemplatesOrganizationRepositoryPath", value, kind);

        Assert.Equal(ApplicationPolicies.None, ReadPolicies());
    }

    [Fact]
    public void Read_ReturnsFirstDiscoveryUrlOfPowerBI()
    {
        // Microsoft documents this value for Power BI Desktop, so the test doesn't take the names from the code.
        string[] paths =
        [
            @"Software\WOW6432Node\Microsoft\Microsoft Power BI",
            @"Software\WOW6432Node\Policies\Microsoft\Microsoft Power BI",
            @"Software\Microsoft\Microsoft Power BI",
            @"Software\Policies\Microsoft\Microsoft Power BI",
        ];

        // Each path comes before the ones that already have a value.
        for (var i = 0; i < paths.Length; i++)
        {
            SetDiscoveryUrl(_localMachine, paths[i], $"https://api{i}.powerbigov.us");

            var expected = new Uri($"https://api{i}.powerbigov.us");
            Assert.Equal(expected, ReadPolicies().PowerBIDiscoveryAddress?.Value);
        }
    }

    [Theory]
    [InlineData("api.powerbigov.us", "api.powerbigov.us")]
    [InlineData("api.powerbigov.us:443", "api.powerbigov.us:443")]
    [InlineData("http://api.powerbigov.us", "http://api.powerbigov.us")]
    [InlineData(@"\\server\share", @"\\server\share")]
    [InlineData(" ", " ")]
    [InlineData(1, "1")]
    public void Read_DoesNotSkipWrongDiscoveryUrl(object value, string expected)
    {
        const string PowerBIKeyPath = @"Software\Microsoft\Microsoft Power BI";
        SetDiscoveryUrl(_localMachine, PowerBIKeyPath, value);
        SetDiscoveryUrl(
            _localMachine,
            @"Software\WOW6432Node\Microsoft\Microsoft Power BI",
            "https://api.powerbigov.us");

        var error = ReadPolicies().PowerBIDiscoveryAddress?.Error;
        Assert.Equal("policies/invalid-discovery-address", error?.Code);
        Assert.Equal($"{_localMachine.Key.Name}\\{PowerBIKeyPath}\nPowerBIDiscoveryUrl: {expected}", error?.Detail);
    }

    [Fact]
    public void Read_DoesNotSkipUnreadableKeyOfPowerBI()
    {
        const string PowerBIKeyPath = @"Software\Policies\Microsoft\Microsoft Power BI";
        SetPolicy(_localMachine, "TelemetryEnabled", 0);
        SetDiscoveryUrl(_localMachine, @"Software\Microsoft\Microsoft Power BI", "https://api.powerbigov.us");
        using var unreadableKey = new UnreadableKey(_localMachine, PowerBIKeyPath);

        var policies = ReadPolicies();

        Assert.False(policies.TelemetryEnabled);
        var error = policies.PowerBIDiscoveryAddress?.Error;
        Assert.Equal("policies/discovery-address-read-failed", error?.Code);
        Assert.StartsWith($@"{_localMachine.Key.Name}\{PowerBIKeyPath}", error?.Detail);
        Assert.IsType<SecurityException>(error?.Exception);
    }

    [Fact]
    public void Read_SkipsEmptyDiscoveryUrl()
    {
        SetDiscoveryUrl(_localMachine, @"Software\Policies\Microsoft\Microsoft Power BI", "");
        Assert.Null(ReadPolicies().PowerBIDiscoveryAddress);

        // Only the computer can set it.
        SetDiscoveryUrl(_currentUser, @"Software\Microsoft\Microsoft Power BI", "https://api.powerbigov.us");
        Assert.Null(ReadPolicies().PowerBIDiscoveryAddress);

        SetDiscoveryUrl(_localMachine, @"Software\Microsoft\Microsoft Power BI", "https://api.powerbigov.us");
        Assert.Equal(new Uri("https://api.powerbigov.us"), ReadPolicies().PowerBIDiscoveryAddress?.Value);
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
        var textPolicies = policies.Where(policy => policy.Element("elements") is not null).ToList();
        var switches = policies.Except(textPolicies).ToList();

        Assert.All(policies, policy =>
        {
            Assert.Equal(KeyPath, (string?)policy.Attribute("key"));
            // The policy can be set for the computer and for the user.
            Assert.Equal("Both", (string?)policy.Attribute("class"));
        });
        Assert.Equal(
            PolicyNames.Select(row => row.Data).Order(),
            switches.Select(policy => (string)policy.Attribute("valueName")!).Order());
        Assert.All(switches, policy =>
        {
            Assert.Equal(1, GetValue(policy, "enabledValue"));
            Assert.Equal(0, GetValue(policy, "disabledValue"));
        });
        var text = Assert.Single(textPolicies.Descendants("text"));
        Assert.Equal("CustomTemplatesOrganizationRepositoryPath", (string?)text.Attribute("valueName"));
        // Group Policy would write a REG_EXPAND_SZ value, which Bravo 1.x ignores.
        Assert.Null(text.Attribute("expandable"));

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

    private static void SetDiscoveryUrl(TemporaryRegistryKey root, string path, object value)
    {
        using var key = root.Key.CreateSubKey(path);
        key.SetValue("PowerBIDiscoveryUrl", value);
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
    /// Takes away the user's right to read a key until the test ends. The key can't be deleted without that right.
    /// </summary>
    private sealed class UnreadableKey : IDisposable
    {
        private readonly string _path;
        private readonly RegistryKey _root;
        private readonly RegistryAccessRule _rule = new(
            WindowsIdentity.GetCurrent().User!,
            RegistryRights.QueryValues | RegistryRights.EnumerateSubKeys,
            AccessControlType.Deny);

        public UnreadableKey(TemporaryRegistryKey root, string path = KeyPath)
        {
            _path = path;
            _root = root.Key;
            _root.CreateSubKey(_path).Dispose();
            ChangeSecurity(security => security.AddAccessRule(_rule));
        }

        public void Dispose()
        {
            ChangeSecurity(security => security.RemoveAccessRule(_rule));
        }

        private void ChangeSecurity(Action<RegistrySecurity> change)
        {
            using var key = _root.OpenSubKey(
                _path,
                RegistryKeyPermissionCheck.ReadWriteSubTree,
                RegistryRights.ChangePermissions | RegistryRights.ReadPermissions)!;
            var security = key.GetAccessControl();
            change(security);
            key.SetAccessControl(security);
        }
    }
}
