using System.Text.Json;
using System.Text.Json.Nodes;
using Bravo.Core.Settings;
using Xunit;

namespace Bravo.Core.Tests.Settings;

public sealed class UserSettingsSerializerTests
{
    // A file from Bravo 1.0.14 with most of the options changed.
    private const string Bravo1File =
        """
        {
          "telemetryEnabled": false,
          "diagnosticLevel": 2,
          "updateChannel": 2,
          "updateCheckEnabled": false,
          "theme": 2,
          "proxy": {
            "type": 2,
            "useDefaultCredentials": false,
            "address": "http://proxy.contoso.com:8080",
            "bypassOnLocal": false,
            "bypassList": ".*\\.contoso\\.com;192\\.168\\..*"
          },
          "useSystemBrowserForAuthentication": true,
          "customTemplatesEnabled": false,
          "customOptions": {
            "sidebarCollapsed": true,
            "locale": "it",
            "editor": {
              "zoom": 1.10
            },
            "templates": [
              {
                "name": "Citt\u00E0 \u0026 paesi"
              }
            ],
            "alerts": {}
          }
        }
        """;

    // The defaults in the format of Bravo 1.0.14, which writes null for a proxy or custom options that aren't set.
    private const string Bravo1DefaultFile =
        """
        {
          "telemetryEnabled": true,
          "diagnosticLevel": 0,
          "updateChannel": 0,
          "updateCheckEnabled": true,
          "theme": 0,
          "proxy": null,
          "useSystemBrowserForAuthentication": false,
          "customTemplatesEnabled": true,
          "customOptions": null
        }
        """;

    [Fact]
    public void Deserialize_ReadsFileOfBravo1()
    {
        var result = UserSettingsSerializer.Deserialize(Bravo1File);

        var expected = new UserSettings
        {
            TelemetryEnabled = false,
            DiagnosticLevel = DiagnosticLevel.Verbose,
            UpdateCheckEnabled = false,
            Theme = Theme.Dark,
            Proxy = new ProxySettings
            {
                Type = ProxyType.Custom,
                UseDefaultCredentials = false,
                Address = "http://proxy.contoso.com:8080",
                BypassOnLocal = false,
                BypassList = @".*\.contoso\.com;192\.168\..*",
            },
            UseSystemBrowserForAuthentication = true,
            CustomTemplatesEnabled = false,
            // JsonObject doesn't support value equality, so the test checks its content below.
            CustomOptions = result.Settings.CustomOptions,
        };
        Assert.Null(result.Error);
        Assert.Equal(expected, result.Settings);
        Assert.Equal("Città & paesi", (string?)result.Settings.CustomOptions?["templates"]?[0]?["name"]);
    }

    [Fact]
    public void Deserialize_ReadsDefaultFileOfBravo1()
    {
        var result = UserSettingsSerializer.Deserialize(Bravo1DefaultFile);

        var expected = UserSettings.Default with
        {
            TelemetryEnabled = true,
        };
        Assert.Null(result.Error);
        Assert.Equal(expected, result.Settings);
    }

    [Fact]
    public void Deserialize_UsesDefaultsForMissingMembers()
    {
        var result = UserSettingsSerializer.Deserialize("{}");

        Assert.Null(result.Error);
        Assert.Equal(UserSettings.Default, result.Settings);
    }

    [Fact]
    public void Deserialize_ReadsNullTelemetryAsNoChoice()
    {
        var result = UserSettingsSerializer.Deserialize("""{ "telemetryEnabled": null }""");

        Assert.Null(result.Error);
        Assert.Null(result.Settings.TelemetryEnabled);
    }

    [Fact]
    public void Deserialize_AcceptsCommentsAndTrailingCommas()
    {
        var result = UserSettingsSerializer.Deserialize(
            """
            {
              // Bravo 1.x also accepts comments and trailing commas.
              "theme": 2,
            }
            """);

        Assert.Equal(Theme.Dark, result.Settings.Theme);
    }

    [Theory]
    [InlineData("telemetryEnabled", "\"true\"")]
    [InlineData("diagnosticLevel", "3")]
    [InlineData("updateCheckEnabled", "1")]
    [InlineData("updateCheckEnabled", "null")]
    [InlineData("theme", "\"dark\"")]
    [InlineData("theme", "3")]
    [InlineData("theme", "-1")]
    [InlineData("proxy", "\"http://proxy.contoso.com\"")]
    [InlineData("proxy", """{ "type": 3, "address": "http://proxy.contoso.com" }""")]
    [InlineData("proxy", """{ "type": 2, "bypassOnLocal": "no" }""")]
    [InlineData("useSystemBrowserForAuthentication", "{}")]
    [InlineData("customTemplatesEnabled", "[]")]
    [InlineData("customOptions", "\"it\"")]
    [InlineData("customOptions", "[]")]
    public void Deserialize_UsesDefaultOnlyForInvalidValue(string name, string value)
    {
        var members = JsonNode.Parse(Bravo1File)!.AsObject();
        members.Remove(name);
        var expected = UserSettingsSerializer.Deserialize(members.ToJsonString()).Settings;
        members[name] = JsonNode.Parse(value);

        var result = UserSettingsSerializer.Deserialize(members.ToJsonString());

        Assert.Equal(UserSettingsError.InvalidValues, result.Error?.Error);
        Assert.Equal($"These settings aren't valid: {name}.", result.Error?.Message);
        AssertEqual(expected, result.Settings);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\0\0\0\0")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{ "theme": 2""")]
    [InlineData("""{ "theme": 2, "theme": 1 }""")]
    public void Deserialize_ReturnsErrorForTextThatIsNotJsonObject(string json)
    {
        var result = UserSettingsSerializer.Deserialize(json);

        Assert.Equal(UserSettingsError.InvalidFile, result.Error?.Error);
        Assert.Equal(UserSettings.Default, result.Settings);
    }

    [Fact]
    public void Serialize_WritesWhatDeserializeReads()
    {
        var (settings, _) = UserSettingsSerializer.Deserialize(Bravo1File);

        var result = UserSettingsSerializer.Deserialize(UserSettingsSerializer.Serialize(settings));

        Assert.Null(result.Error);
        AssertEqual(settings, result.Settings);
    }

    [Fact]
    public void Serialize_WritesDefaults()
    {
        var json = UserSettingsSerializer.Serialize(UserSettings.Default);

        Assert.Equal(new UserSettingsReadResult(UserSettings.Default), UserSettingsSerializer.Deserialize(json));
    }

    /// <summary>
    /// Compares the custom options on their own, because <see cref="JsonObject"/> doesn't support value equality.
    /// </summary>
    private static void AssertEqual(UserSettings expected, UserSettings actual)
    {
        Assert.True(JsonNode.DeepEquals(expected.CustomOptions, actual.CustomOptions));

        var expectedWithSameOptions = expected with
        {
            CustomOptions = actual.CustomOptions,
        };
        Assert.Equal(expectedWithSameOptions, actual);
    }
}
