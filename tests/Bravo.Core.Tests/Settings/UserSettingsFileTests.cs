using System;
using System.IO;
using System.Text.Json;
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
        Assert.Equal(UserSettingsError.InvalidValues, error?.Error);
        Assert.Equal("These settings aren't valid: theme, proxy.", error?.Message);
    }

    [Fact]
    public void Read_ReportsInvalidFile()
    {
        File.WriteAllText(_path, "This isn't JSON.");

        var (settings, error) = _settingsFile.Read();

        Assert.Equal(UserSettings.Default, settings);
        Assert.Equal(UserSettingsError.InvalidFile, error?.Error);
        Assert.IsAssignableFrom<JsonException>(error?.InnerException);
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
        Assert.Equal(UserSettingsError.ReadFailed, error?.Error);
    }

    [Fact]
    public void Read_ReportsFileThatCannotBeOpened()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Linux doesn't lock an open file.");
        File.WriteAllText(_path, """{ "theme": 2 }""");
        using var stream = File.Open(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var (settings, error) = _settingsFile.Read();

        Assert.Equal(UserSettings.Default, settings);
        Assert.Equal(UserSettingsError.ReadFailed, error?.Error);
        Assert.IsAssignableFrom<IOException>(error?.InnerException);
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
        Assert.Equal(UserSettingsError.SaveFailed, result.Error?.Error);
        Assert.IsType<UnauthorizedAccessException>(result.Error?.InnerException);
        Assert.Equal(Content, File.ReadAllText(_path));
    }

    [Fact]
    public void Save_AcceptsCallsFromSeveralThreads()
    {
        Parallel.For(0, 20, _ => Save(_settingsFile, s_darkTheme));

        Assert.Equal(new UserSettingsReadResult(s_darkTheme), _settingsFile.Read());
    }

    private static void Save(UserSettingsFile settingsFile, UserSettings settings)
    {
        var result = settingsFile.Save(settings);

        Assert.True(result.IsSuccess, result.IsSuccess ? null : result.Error.ToString());
    }
}
