using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Bravo.Core.Policies;
using Bravo.Platform.Windows.Policies;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Policies;

/// <summary>
/// Tests the Group Policy administrative templates in <c>policies/</c>, which administrators deploy. The
/// templates must keep every policy's registry key, value name, and values, because administrators have
/// already deployed them, and <see cref="RegistryPolicyReader"/> must read what the templates write.
/// </summary>
public sealed partial class PolicyTemplateTests : IDisposable
{
    private const string TemplateKey = "Template";

    private static readonly string s_directory = Path.Combine(AppContext.BaseDirectory, "policies");

    private readonly TemporaryRegistryKey _registry = new();

    /// <summary>
    /// The policies in the templates, each with the registry values that it writes. An on/off policy writes
    /// one value for Enabled and one for Disabled. UpdateChannel writes one value for each update channel.
    /// </summary>
    public static TheoryData<string, int[]> DeployedPolicies => new()
    {
        { "TelemetryEnabled", [1, 0] },
        { "UseSystemBrowserForAuthentication", [1, 0] },
        { "UpdateChannel", [0, 2] },
        { "UpdateCheckEnabled", [1, 0] },
        { "CustomTemplatesEnabled", [1, 0] },
    };

    public void Dispose()
    {
        _registry.Dispose();
    }

    [Theory]
    [MemberData(nameof(DeployedPolicies))]
    public void Template_Policy_WritesTheDeployedValuesToThePolicyKey(string name, int[] values)
    {
        var policy = FindPolicy(name);

        Assert.Equal(RegistryPolicyReader.KeyName, (string?)policy.Attribute("key"));
        Assert.Equal(name, ReadValueName(policy));
        Assert.Equal(values, ReadWrittenValues(policy));
    }

    [Fact]
    public void Template_Policies_AreTheDeployedPolicies()
    {
        var names = LoadTemplate("bravo.admx").Descendants("policy").Select(policy => (string?)policy.Attribute("name"));

        string[] expected = ["TelemetryEnabled", "UseSystemBrowserForAuthentication", "UpdateChannel", "UpdateCheckEnabled", "CustomTemplatesEnabled"];
        Assert.Equal(expected, names);
    }

    // The values that the template writes for Enabled and Disabled are the values that the application reads as
    // true and false.
    [Theory]
    [InlineData("TelemetryEnabled")]
    [InlineData("UseSystemBrowserForAuthentication")]
    [InlineData("UpdateCheckEnabled")]
    [InlineData("CustomTemplatesEnabled")]
    public void Read_ValuesThatTheTemplateWrites_AreTrueAndFalse(string name)
    {
        var policy = FindPolicy(name);
        var property = typeof(ApplicationPolicies).GetProperty(name)!;
        var read = new List<object?>();

        foreach (var value in ReadWrittenValues(policy))
        {
            _registry.SetValue(TemplateKey, name, value, RegistryValueKind.DWord);
            read.Add(property.GetValue(RegistryPolicyReader.Read([_registry.GetPolicyKey(TemplateKey)], NullLogger.Instance)));
        }

        Assert.Equal<object?>([true, false], read);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Read_UpdateChannelThatTheTemplateWrites_IsIgnored(int channel)
    {
        Assert.Contains(channel, ReadWrittenValues(FindPolicy("UpdateChannel")));
        _registry.SetValue(TemplateKey, "UpdateChannel", channel, RegistryValueKind.DWord);

        Assert.Equal(ApplicationPolicies.None, RegistryPolicyReader.Read([_registry.GetPolicyKey(TemplateKey)], NullLogger.Instance));
    }

    // The Group Policy editors reject a template whose ADML language file lacks a string or a presentation that
    // the template references.
    [Theory]
    [InlineData("bravo")]
    [InlineData("sqlbi")]
    public void Template_EveryResourceItReferences_IsInItsLanguageFile(string name)
    {
        var template = LoadTemplate($"{name}.admx");
        var resources = LoadTemplate(Path.Combine("en-US", $"{name}.adml"));

        var referenced = ResourceReference().Matches(template.ToString()).Select(match => match.Value).Distinct();
        var defined = resources.Descendants("string").Select(text => $"$(string.{(string?)text.Attribute("id")})")
            .Concat(resources.Descendants("presentation").Select(presentation => $"$(presentation.{(string?)presentation.Attribute("id")})"));

        Assert.Empty(referenced.Except(defined));
    }

    [Theory]
    [InlineData("bravo")]
    [InlineData("sqlbi")]
    public void Template_LanguageFile_HasTheRevisionThatTheTemplateRequires(string name)
    {
        var template = LoadTemplate($"{name}.admx");
        var resources = LoadTemplate(Path.Combine("en-US", $"{name}.adml"));

        var required = new Version((string)template.Descendants("resources").Single().Attribute("minRequiredRevision")!);
        var revision = new Version((string)resources.Root!.Attribute("revision")!);

        Assert.True(revision >= required, $"{name}.adml has revision {revision}, but {name}.admx requires {required}.");
    }

    private static XElement FindPolicy(string name)
    {
        return LoadTemplate("bravo.admx").Descendants("policy").Single(policy => (string?)policy.Attribute("name") == name);
    }

    // An on/off policy has its registry value name on the policy element. UpdateChannel has it on its enum
    // element.
    private static string? ReadValueName(XElement policy)
    {
        return (string?)policy.Attribute("valueName") ?? (string?)policy.Descendants("enum").Single().Attribute("valueName");
    }

    // Returns the decimal values that the policy writes. For an on/off policy, they're the value for Enabled
    // followed by the value for Disabled. For UpdateChannel, there's one value for each item of the enum
    // element.
    private static int[] ReadWrittenValues(XElement policy)
    {
        return [.. policy.Descendants("decimal").Select(value => (int)value.Attribute("value")!)];
    }

    private static XDocument LoadTemplate(string relativePath)
    {
        return XDocument.Load(Path.Combine(s_directory, relativePath));
    }

    [GeneratedRegex(@"\$\((string|presentation)\.[A-Za-z0-9_]+\)")]
    private static partial Regex ResourceReference();
}
