using System;
using Bravo.Core.Policies;
using Bravo.Platform.Windows.Policies;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Policies;

public sealed class RegistryPolicyReaderTests : IDisposable
{
    private const string First = "First";
    private const string Second = "Second";

    private static readonly string[] s_multiStringOfOne = ["1"];
    private static readonly byte[] s_binaryOfOne = [1, 0, 0, 0];

    private readonly TemporaryRegistryKey _registry = new();
    private readonly RecordingLogger<RegistryPolicyReaderTests> _logger = new();

    // The values that the administrative templates write for Enabled and Disabled. The templates have no policy
    // for BuiltInTemplatesEnabled, which takes the same two values.
    public static TheoryData<string, int, ApplicationPolicies> BooleanPolicies => new()
    {
        { "TelemetryEnabled", 1, new() { TelemetryEnabled = true } },
        { "TelemetryEnabled", 0, new() { TelemetryEnabled = false } },
        { "UpdateCheckEnabled", 1, new() { UpdateCheckEnabled = true } },
        { "UpdateCheckEnabled", 0, new() { UpdateCheckEnabled = false } },
        { "UseSystemBrowserForAuthentication", 1, new() { UseSystemBrowserForAuthentication = true } },
        { "UseSystemBrowserForAuthentication", 0, new() { UseSystemBrowserForAuthentication = false } },
        { "BuiltInTemplatesEnabled", 1, new() { BuiltInTemplatesEnabled = true } },
        { "BuiltInTemplatesEnabled", 0, new() { BuiltInTemplatesEnabled = false } },
        { "CustomTemplatesEnabled", 1, new() { CustomTemplatesEnabled = true } },
        { "CustomTemplatesEnabled", 0, new() { CustomTemplatesEnabled = false } },
    };

    public static TheoryData<object, RegistryValueKind> ValuesOfAnotherType => new()
    {
        { "1", RegistryValueKind.String },
        { "1", RegistryValueKind.ExpandString },
        { s_multiStringOfOne, RegistryValueKind.MultiString },
        { 1L, RegistryValueKind.QWord },
        { s_binaryOfOne, RegistryValueKind.Binary },
    };

    public void Dispose()
    {
        _registry.Dispose();
    }

    // Administrators have deployed policies to these two keys.
    [Fact]
    public void Keys_Default_AreTheMachineKeyAndThenTheUserKey()
    {
        var options = new RegistryPolicyReaderOptions();

        RegistryPolicyKey[] expected =
        [
            new(Registry.LocalMachine, @"Software\Policies\SQLBI\Bravo\OptionSettings"),
            new(Registry.CurrentUser, @"Software\Policies\SQLBI\Bravo\OptionSettings"),
        ];
        Assert.Equal(expected, options.Keys);
    }

    [Fact]
    public void Read_NoKeys_ReturnsNoPolicy()
    {
        Assert.Equal(ApplicationPolicies.None, RegistryPolicyReader.Read([], _logger));
    }

    [Fact]
    public void Read_KeyDoesNotExist_ReturnsNoPolicy()
    {
        Assert.Equal(ApplicationPolicies.None, RegistryPolicyReader.Read([_registry.GetPolicyKey(First)], _logger));
    }

    [Theory]
    [MemberData(nameof(BooleanPolicies))]
    public void Read_DWordOfOneOrZero_IsTrueOrFalse(string valueName, int value, ApplicationPolicies expected)
    {
        _registry.SetValue(First, valueName, value, RegistryValueKind.DWord);

        Assert.Equal(expected, RegistryPolicyReader.Read([_registry.GetPolicyKey(First)], _logger));
        Assert.Empty(_logger.Records);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void Read_DWordOfAnotherNumber_IsNotConfiguredAndLogsAWarning(int value)
    {
        _registry.SetValue(First, "TelemetryEnabled", value, RegistryValueKind.DWord);

        Assert.Equal(ApplicationPolicies.None, RegistryPolicyReader.Read([_registry.GetPolicyKey(First)], _logger));
        AssertInvalidValueWarning("TelemetryEnabled");
    }

    [Theory]
    [MemberData(nameof(ValuesOfAnotherType))]
    public void Read_BooleanPolicyOfAnotherType_IsNotConfiguredAndLogsAWarning(object value, RegistryValueKind kind)
    {
        _registry.SetValue(First, "UpdateCheckEnabled", value, kind);

        Assert.Equal(ApplicationPolicies.None, RegistryPolicyReader.Read([_registry.GetPolicyKey(First)], _logger));
        AssertInvalidValueWarning("UpdateCheckEnabled");
    }

    [Theory]
    [InlineData(@"\\contoso\templates")]
    [InlineData(@"%USERPROFILE%\Templates")]
    [InlineData("")]
    public void Read_DirectoryAsAString_IsTheTextAsWritten(string directory)
    {
        _registry.SetValue(First, "CustomTemplatesOrganizationRepositoryPath", directory, RegistryValueKind.String);

        var policies = RegistryPolicyReader.Read([_registry.GetPolicyKey(First)], _logger);

        Assert.Equal(directory, policies.CustomTemplatesOrganizationRepositoryPath);
    }

    [Fact]
    public void Read_DirectoryAsAnExpandableString_IsNotConfiguredAndLogsAWarning()
    {
        _registry.SetValue(First, "CustomTemplatesOrganizationRepositoryPath", @"%USERPROFILE%\Templates", RegistryValueKind.ExpandString);

        Assert.Equal(ApplicationPolicies.None, RegistryPolicyReader.Read([_registry.GetPolicyKey(First)], _logger));
        AssertInvalidValueWarning("CustomTemplatesOrganizationRepositoryPath");
    }

    // The application has no update channels, so it ignores the UpdateChannel value, whatever it is.
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Read_UpdateChannel_IsIgnored(int channel)
    {
        _registry.SetValue(First, "UpdateChannel", channel, RegistryValueKind.DWord);

        Assert.Equal(ApplicationPolicies.None, RegistryPolicyReader.Read([_registry.GetPolicyKey(First)], _logger));
        Assert.Empty(_logger.Records);
    }

    [Fact]
    public void Read_ValueInBothKeys_IsTheValueInTheFirstKey()
    {
        _registry.SetValue(First, "TelemetryEnabled", 0, RegistryValueKind.DWord);
        _registry.SetValue(Second, "TelemetryEnabled", 1, RegistryValueKind.DWord);

        var policies = RegistryPolicyReader.Read([_registry.GetPolicyKey(First), _registry.GetPolicyKey(Second)], _logger);

        Assert.Equal(new ApplicationPolicies { TelemetryEnabled = false }, policies);
    }

    // Each value is read on its own. The first key doesn't hide a value in the second key that it doesn't have
    // itself.
    [Fact]
    public void Read_ValuesInDifferentKeys_AreAllRead()
    {
        _registry.SetValue(First, "TelemetryEnabled", 0, RegistryValueKind.DWord);
        _registry.SetValue(Second, "UpdateCheckEnabled", 0, RegistryValueKind.DWord);
        _registry.SetValue(Second, "CustomTemplatesOrganizationRepositoryPath", @"\\contoso\templates", RegistryValueKind.String);

        var policies = RegistryPolicyReader.Read([_registry.GetPolicyKey(First), _registry.GetPolicyKey(Second)], _logger);

        var expected = new ApplicationPolicies
        {
            TelemetryEnabled = false,
            UpdateCheckEnabled = false,
            CustomTemplatesOrganizationRepositoryPath = @"\\contoso\templates",
        };
        Assert.Equal(expected, policies);
    }

    [Fact]
    public void Read_InvalidValueInTheFirstKey_IsTheValueInTheSecondKey()
    {
        _registry.SetValue(First, "UpdateCheckEnabled", 2, RegistryValueKind.DWord);
        _registry.SetValue(Second, "UpdateCheckEnabled", 0, RegistryValueKind.DWord);

        var policies = RegistryPolicyReader.Read([_registry.GetPolicyKey(First), _registry.GetPolicyKey(Second)], _logger);

        Assert.Equal(new ApplicationPolicies { UpdateCheckEnabled = false }, policies);
    }

    // This test writes the application's policy keys, so it runs only on a GitHub Actions runner, which runs
    // elevated and is discarded after the run.
    [Fact]
    public void Read_DefaultKeys_ReadsTheMachineKeyAndThenTheUserKeyValueByValue()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true",
            "This test writes the application's policy keys, so it runs only on a GitHub Actions runner.");
        const string VendorKeyName = @"Software\Policies\SQLBI";
        Assert.Null(Registry.LocalMachine.OpenSubKey(VendorKeyName));
        Assert.Null(Registry.CurrentUser.OpenSubKey(VendorKeyName));

        try
        {
            using (var machine = Registry.LocalMachine.CreateSubKey(RegistryPolicyReader.KeyName))
            {
                machine.SetValue("TelemetryEnabled", 0, RegistryValueKind.DWord);
                machine.SetValue("UpdateCheckEnabled", 2, RegistryValueKind.DWord);
            }

            using (var user = Registry.CurrentUser.CreateSubKey(RegistryPolicyReader.KeyName))
            {
                user.SetValue("TelemetryEnabled", 1, RegistryValueKind.DWord);
                user.SetValue("UpdateCheckEnabled", 0, RegistryValueKind.DWord);
                user.SetValue("CustomTemplatesEnabled", 0, RegistryValueKind.DWord);
            }

            var policies = RegistryPolicyReader.Read(new RegistryPolicyReaderOptions().Keys, _logger);

            var expected = new ApplicationPolicies { TelemetryEnabled = false, UpdateCheckEnabled = false, CustomTemplatesEnabled = false };
            Assert.Equal(expected, policies);
        }
        finally
        {
            Registry.LocalMachine.DeleteSubKeyTree(VendorKeyName, throwOnMissingSubKey: false);
            Registry.CurrentUser.DeleteSubKeyTree(VendorKeyName, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void Read_KeyCannotBeRead_ThrowsAndNamesTheKey()
    {
        _registry.SetValue(Second, "TelemetryEnabled", 0, RegistryValueKind.DWord);
        _registry.DenyRead(Second);

        var exception = Assert.Throws<PolicyReadException>(
            () => RegistryPolicyReader.Read([_registry.GetPolicyKey(First), _registry.GetPolicyKey(Second)], _logger));

        Assert.Equal($@"HKEY_CURRENT_USER\{_registry.Name}\{Second}", exception.KeyName);
    }

    // The warning names the value and the key, so that an administrator can find the value to correct.
    private void AssertInvalidValueWarning(string valueName)
    {
        var record = Assert.Single(_logger.Records);
        Assert.Equal((LogLevel.Warning, 1), (record.Level, record.EventId.Id));
        Assert.Contains($"'{valueName}'", record.Message, StringComparison.Ordinal);
        Assert.Contains($@"'HKEY_CURRENT_USER\{_registry.Name}\{First}'", record.Message, StringComparison.Ordinal);
    }
}
