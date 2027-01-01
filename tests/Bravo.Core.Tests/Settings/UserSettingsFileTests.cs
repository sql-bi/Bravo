using System;
using System.IO;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Core.Settings;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.Settings;

public sealed class UserSettingsFileTests : IDisposable
{
    private static readonly UserSettings s_darkTheme = new()
    {
        Theme = Theme.Dark,
    };

    private readonly string _backupPath;
    private readonly TemporaryFolder _folder = new();
    private readonly string _path;
    private readonly UserSettingsFile _settingsFile;

    public UserSettingsFileTests()
    {
        _path = Path.Combine(_folder.Path, "usersettings.json");
        _backupPath = Path.Combine(_folder.Path, "usersettings.backup.json");
        _settingsFile = new UserSettingsFile(new DataFolder(_folder.Path));
    }

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void Read_ReturnsDefaultsWhenFileIsMissing()
    {
        var result = _settingsFile.Read();

        Assert.Equal(new UserSettingsReadResult(UserSettings.Default), result);
        Assert.False(File.Exists(_path));
    }

    [Fact]
    public void Read_ReturnsDefaultsWhenFolderIsMissing()
    {
        var settingsFile = new UserSettingsFile(new DataFolder(Path.Combine(_folder.Path, "Missing")));

        var result = settingsFile.Read();

        Assert.Equal(new UserSettingsReadResult(UserSettings.Default), result);
    }

    [Fact]
    public void Read_ReportsInvalidValues()
    {
        File.WriteAllText(_path, """{ "theme": "dark", "updateCheckEnabled": false, "proxy": 1 }""");

        var (settings, error) = _settingsFile.Read();

        Assert.False(settings.UpdateCheckEnabled);
        Assert.Equal(Theme.Auto, settings.Theme);
        Assert.Equal("settings/invalid-values", error?.Code);
        Assert.Equal("These settings aren't valid: theme, proxy.", error?.Exception?.Message);
    }

    [Fact]
    public void Read_ReportsInvalidFile()
    {
        File.WriteAllText(_path, "This isn't JSON.");

        var (settings, error) = _settingsFile.Read();

        Assert.Equal(UserSettings.Default, settings);
        Assert.Equal("settings/invalid-file", error?.Code);
        Assert.IsAssignableFrom<JsonException>(error?.Exception);
    }

    [Theory]
    [InlineData("""{ "theme": "dark" }""")]
    [InlineData("This isn't JSON.")]
    public void Read_KeepsBackupOfFileThatIsNotValid(string content)
    {
        File.WriteAllText(_backupPath, "An earlier backup.");
        File.WriteAllText(_path, content);

        _settingsFile.Read();
        Save(_settingsFile, s_darkTheme);
        // The file is now valid, so reading it again must not touch the backup.
        _settingsFile.Read();

        Assert.Equal(content, File.ReadAllText(_backupPath));
        Assert.Equal(new UserSettingsReadResult(s_darkTheme), _settingsFile.Read());
    }

    [Fact]
    public void Read_ReportsReadFailedWithoutBackupOfInvalidFile()
    {
        File.WriteAllText(_path, "This isn't JSON.");
        // A folder with the same name as the backup makes the copy fail on any operating system.
        Directory.CreateDirectory(_backupPath);

        var (settings, error) = _settingsFile.Read();

        Assert.Equal(UserSettings.Default, settings);
        Assert.Equal("settings/read-failed", error?.Code);
    }

    [Fact]
    public void Read_ReportsFileThatCannotBeOpened()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Linux doesn't lock an open file.");
        File.WriteAllText(_path, """{ "theme": 2 }""");
        using var stream = File.Open(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var (settings, error) = _settingsFile.Read();

        Assert.Equal(UserSettings.Default, settings);
        Assert.Equal("settings/read-failed", error?.Code);
        Assert.IsAssignableFrom<IOException>(error?.Exception);
    }

    [Fact]
    public void Save_CreatesFileAndFolder()
    {
        var settingsFile = new UserSettingsFile(new DataFolder(Path.Combine(_folder.Path, "New")));

        Save(settingsFile, s_darkTheme);

        Assert.Equal(new UserSettingsReadResult(s_darkTheme), settingsFile.Read());
    }

    [Fact]
    public void Save_LeavesOnlySettingsFileInFolder()
    {
        Save(_settingsFile, UserSettings.Default);
        Save(_settingsFile, s_darkTheme);

        Assert.Equal([_path], Directory.GetFiles(_folder.Path));
    }

    [Fact]
    public void Save_ReturnsErrorAndKeepsFileThatCannotBeReplaced()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Linux replaces a read-only file.");
        const string Content = """{ "theme": 1 }""";
        File.WriteAllText(_path, Content);
        File.SetAttributes(_path, FileAttributes.ReadOnly);

        var result = _settingsFile.Save(s_darkTheme);

        File.SetAttributes(_path, FileAttributes.Normal);
        Assert.Equal("settings/save-failed", result.Error?.Code);
        Assert.IsType<UnauthorizedAccessException>(result.Error?.Exception);
        Assert.Equal(Content, File.ReadAllText(_path));
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void Save_KeepsOldSettingsWhenWritingFails()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Linux doesn't lock an open file.");
        Save(_settingsFile, s_darkTheme);
        using (var stream = File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            // Others can open the file and empty it, but not write to it, as if the disk were full.
            stream.Lock(0, long.MaxValue);

            var result = _settingsFile.Save(UserSettings.Default);

            Assert.Equal("settings/save-failed", result.Error?.Code);
        }

        Assert.Equal(new UserSettingsReadResult(s_darkTheme), _settingsFile.Read());
    }

    [Fact]
    public void Save_AcceptsCallsFromSeveralThreads()
    {
        Parallel.For(0, 20, _ => Save(_settingsFile, s_darkTheme));

        Assert.Equal(new UserSettingsReadResult(s_darkTheme), _settingsFile.Read());
    }

    /// <summary>
    /// The page saves its options while the user adds a date template, for example.
    /// </summary>
    [Fact]
    public void Update_KeepsChangesFromSeveralThreads()
    {
        Save(_settingsFile, new UserSettings { CustomOptions = new JsonObject { ["count"] = 0 } });

        Parallel.For(0, 20, _ => _settingsFile.Update(settings => settings with
        {
            CustomOptions = new JsonObject { ["count"] = (int)settings.CustomOptions!["count"]! + 1 },
        }));

        Assert.Equal(20, (int?)_settingsFile.Read().Settings.CustomOptions!["count"]);
    }

    [Fact]
    public void Update_ChangesNothingIfFileCannotBeOpened()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Linux doesn't lock an open file.");
        Save(_settingsFile, s_darkTheme);
        using (File.Open(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var result = _settingsFile.Update(_ => throw new InvalidOperationException("The settings aren't known."));

            Assert.Equal("settings/read-failed", result.Error?.Code);
        }

        Assert.Equal(new UserSettingsReadResult(s_darkTheme), _settingsFile.Read());
    }

    private static void Save(UserSettingsFile settingsFile, UserSettings settings)
    {
        var result = settingsFile.Save(settings);

        Assert.True(result.IsSuccess, result.Error?.ToString());
    }
}
