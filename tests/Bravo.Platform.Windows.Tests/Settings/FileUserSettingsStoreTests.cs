using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Hosting;
using Bravo.Core.Settings;
using Bravo.Desktop.Tests;
using Bravo.Platform.Windows.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Settings;

public sealed class FileUserSettingsStoreTests : IDisposable
{
    private const int ReadFailedEventId = 1;
    private const int SaveFailedEventId = 2;
    private const int InvalidMembersEventId = 3;
    private const int ChangedHandlerFailedEventId = 4;

    private static readonly TimeSpan s_retryDelay = TimeSpan.FromMilliseconds(100);

    private static readonly UserSettings s_everythingChanged = new()
    {
        TelemetryEnabled = false,
        DiagnosticLevel = DiagnosticLevel.Verbose,
        UpdateCheckEnabled = false,
        Theme = Theme.Light,
        Proxy = new ProxySettings
        {
            Type = ProxyType.Custom,
            UseDefaultCredentials = false,
            Address = "proxy.contoso.com:8080",
            BypassOnLocal = false,
            BypassList = @".*\.contoso\.com;10\..*",
        },
        UseSystemBrowserForAuthentication = true,
        CustomTemplatesEnabled = false,
    };

    private readonly TemporaryDirectory _appData = new();
    private readonly IInstallationReader _installation = Substitute.For<IInstallationReader>();
    private readonly FakeTimeProvider _time = new();
    private readonly RecordingLogger<FileUserSettingsStore> _logger = new();
    private readonly string _path;

    public FileUserSettingsStoreTests()
    {
        _path = _appData.Combine("usersettings.json");
    }

    public void Dispose()
    {
        _appData.Dispose();
    }

    [Fact]
    public void Current_NoFile_IsTheDefaults()
    {
        using var store = CreateStore();

        Assert.Equal(UserSettings.Default, store.Current);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Current_NoFile_HasTheTelemetryChoiceMadeDuringInstallation(bool telemetryEnabled)
    {
        _installation.ReadTelemetryEnabled().Returns(telemetryEnabled);
        using var store = CreateStore();

        Assert.Equal(telemetryEnabled, store.Current.TelemetryEnabled);
    }

    // The file has null for the proxy settings.
    [Fact]
    public void Current_FileOf1014_HasItsSettingsRegardlessOfTheChoiceMadeDuringInstallation()
    {
        File.WriteAllText(_path, Release1014.ThemeOnlyFile);
        _installation.ReadTelemetryEnabled().Returns(false);
        using var store = CreateStore();

        Assert.Equal(UserSettings.Default with { Theme = Theme.Dark }, store.Current);
        Assert.False(store.ReadFailed);
        Assert.Empty(_logger.Records);
    }

    [Fact]
    public void Current_FileOf1014WithEverythingChanged_HasEverySetting()
    {
        File.WriteAllText(_path, Release1014.EverythingChangedFile);
        using var store = CreateStore();

        Assert.Equal(s_everythingChanged, store.Current with { CustomOptions = null });
        Assert.Empty(_logger.Records);
    }

    [Fact]
    public void Current_FileOf1014WithEverythingChanged_HasTheCustomOptionsUnchanged()
    {
        using var file = JsonDocument.Parse(Release1014.EverythingChangedFile);
        File.WriteAllText(_path, Release1014.EverythingChangedFile);
        using var store = CreateStore();

        var customOptions = store.Current.CustomOptions;

        Assert.True(JsonElement.DeepEquals(file.RootElement.GetProperty("customOptions"), customOptions!.Value));
    }

    [Fact]
    public void Current_EmptyObject_IsTheDefaults()
    {
        File.WriteAllText(_path, "{}");
        using var store = CreateStore();

        Assert.Equal(UserSettings.Default, store.Current);
        Assert.False(store.ReadFailed);
    }

    [Theory]
    [InlineData("""{ "theme": "Dark" }""")]
    [InlineData("""{ "theme": 7 }""")]
    [InlineData("""{ "theme": 1.5 }""")]
    [InlineData("""{ "theme": null }""")]
    [InlineData("""{ "telemetryEnabled": "false" }""")]
    [InlineData("""{ "telemetryEnabled": 0 }""")]
    [InlineData("""{ "diagnosticLevel": -1 }""")]
    [InlineData("""{ "proxy": "System" }""")]
    [InlineData("""{ "proxy": { "type": 9 } }""")]
    [InlineData("""{ "Theme": 2 }""")]
    public void Current_MemberOfAnotherTypeOrOutOfRange_IsTheDefaultOfThatSetting(string json)
    {
        File.WriteAllText(_path, json);
        using var store = CreateStore();

        Assert.Equal(UserSettings.Default, store.Current);
        Assert.False(store.ReadFailed);
    }

    // The warning names the members, never their values. A member with another letter case isn't a setting.
    [Fact]
    public void Current_MembersThatAreNotValid_LogsAWarningThatNamesThem()
    {
        File.WriteAllText(_path, """{ "theme": "Dark", "Theme": 2, "telemetryEnabled": false, "proxy": { "type": 9 } }""");
        using var store = CreateStore();

        var record = Assert.Single(_logger.Records);
        Assert.Equal(UserSettings.Default with { TelemetryEnabled = false }, store.Current);
        Assert.Equal((LogLevel.Warning, InvalidMembersEventId), (record.Level, record.EventId.Id));
        Assert.Contains("aren't valid: theme, proxy.type.", record.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Current_FileWithCommentsAndTrailingCommas_IsRead()
    {
        var json = """
            {
              // Written by hand
              "theme": 2, /* dark */
            }
            """;
        File.WriteAllText(_path, json);
        using var store = CreateStore();

        Assert.Equal(Theme.Dark, store.Current.Theme);
    }

    [Theory]
    [InlineData("""{ "proxy": { "type": 2, "address": "http://exa mple" } }""")]
    [InlineData("""{ "proxy": { "type": 2, "address": "ftp://proxy.contoso.com" } }""")]
    [InlineData("""{ "proxy": { "type": 2, "bypassList": "intranet;(unclosed" } }""")]
    public void Current_ProxyThatTheApiWouldReject_IsTheDefaultProxySettingsAndLogsAWarning(string json)
    {
        File.WriteAllText(_path, json);
        using var store = CreateStore();

        var record = Assert.Single(_logger.Records);
        Assert.Equal(new ProxySettings(), store.Current.Proxy);
        Assert.False(store.ReadFailed);
        Assert.Equal((LogLevel.Warning, InvalidMembersEventId), (record.Level, record.EventId.Id));
        Assert.Contains("aren't valid: proxy.", record.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Current_ProxyAddressIsWhiteSpace_HasNoAddress()
    {
        File.WriteAllText(_path, """{ "proxy": { "type": 2, "address": "  " } }""");
        using var store = CreateStore();

        Assert.Equal(new ProxySettings { Type = ProxyType.Custom }, store.Current.Proxy);
    }

    [Fact]
    public void Current_FileIsNotJson_IsTheDefaultsAndLogsAWarning()
    {
        File.WriteAllText(_path, "{ \"theme\": 2");
        using var store = CreateStore();

        var record = Assert.Single(_logger.Records);
        Assert.Equal(UserSettings.Default, store.Current);
        Assert.Equal((LogLevel.Warning, ReadFailedEventId), (record.Level, record.EventId.Id));
        Assert.IsType<JsonException>(record.Exception, exactMatch: false);
    }

    [Fact]
    public void Current_FileIsNotJson_LeavesTheFileUnchanged()
    {
        File.WriteAllText(_path, "{ \"theme\": 2");
        using var store = CreateStore();

        Assert.Equal("{ \"theme\": 2", File.ReadAllText(_path));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{ "theme": 2""")]
    [InlineData("not JSON")]
    public void ReadFailed_FileIsNotAJsonObject_IsTrue(string text)
    {
        File.WriteAllText(_path, text);
        using var store = CreateStore();

        Assert.True(store.ReadFailed);
    }

    // Another process, such as antivirus software, has the file open while the first attempt runs. Without the
    // retry, the settings would be the defaults and the next save would overwrite a valid file.
    [Fact]
    public async Task Current_FileIsOpenInAnotherProcessForAMoment_IsReadOnALaterAttempt()
    {
        File.WriteAllText(_path, Release1014.ThemeOnlyFile);
        var open = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var close = Task.Run(
            async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50));
                await open.DisposeAsync();
            },
            TestContext.Current.CancellationToken);

        using var store = CreateStore();
        await close;

        Assert.Equal(UserSettings.Default with { Theme = Theme.Dark }, store.Current);
        Assert.False(store.ReadFailed);
        Assert.Empty(_logger.Records);
    }

    // The file stays open for every attempt, so the settings are read as if the file weren't JSON.
    [Fact]
    public void Current_FileIsOpenInAnotherProcessWithoutSharing_IsTheDefaultsAndTheReadFailed()
    {
        File.WriteAllText(_path, Release1014.ThemeOnlyFile);
        using var open = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using var store = CreateStore();

        var record = Assert.Single(_logger.Records);
        Assert.Equal(UserSettings.Default, store.Current);
        Assert.True(store.ReadFailed);
        Assert.Equal((LogLevel.Warning, ReadFailedEventId), (record.Level, record.EventId.Id));
    }

    [Fact]
    public void ReadFailed_NoFile_IsFalse()
    {
        using var store = CreateStore();

        Assert.False(store.ReadFailed);
        Assert.Empty(_logger.Records);
    }

    [Fact]
    public async Task SaveAsync_Settings_AreReadByTheNextStore()
    {
        var settings = UserSettings.Default with { Theme = Theme.Light, DiagnosticLevel = DiagnosticLevel.Basic };
        using (var store = CreateStore())
        {
            await store.SaveAsync(settings, TestContext.Current.CancellationToken);
        }

        using var next = CreateStore();

        Assert.Equal(settings, next.Current);
    }

    [Fact]
    public async Task SaveAsync_EverySettingChanged_WritesAFileThatVersion1014ReadsAsTheSameSettings()
    {
        using var store = CreateStore();

        await store.SaveAsync(s_everythingChanged, TestContext.Current.CancellationToken);

        var read = ReadFileAsVersion1014();
        Assert.Equal(
            (false, Release1014.DiagnosticLevelType.Verbose, false, Release1014.ThemeType.Light, true, false),
            (read.TelemetryEnabled, read.DiagnosticLevel, read.UpdateCheckEnabled, read.Theme,
                read.UseSystemBrowserForAuthentication, read.CustomTemplatesEnabled));
        Assert.Equal(
            (Release1014.ProxyType.Custom, false, "proxy.contoso.com:8080", false, @".*\.contoso\.com;10\..*"),
            (read.Proxy!.Type, read.Proxy.UseDefaultCredentials, read.Proxy.Address, read.Proxy.BypassOnLocal,
                read.Proxy.BypassList));
    }

    // updateChannel is a file member that this version has no setting for.
    [Fact]
    public async Task SaveAsync_FileOf1014_WritesBackTheMemberThatIsNotASetting()
    {
        File.WriteAllText(_path, Release1014.EverythingChangedFile);
        using var store = CreateStore();

        await store.SaveAsync(UserSettings.Default, TestContext.Current.CancellationToken);

        Assert.Equal(Release1014.UpdateChannelType.Dev, ReadFileAsVersion1014().UpdateChannel);
    }

    [Fact]
    public async Task SaveAsync_ProxyWithAMemberThatIsNotASetting_WritesItBack()
    {
        File.WriteAllText(_path, """{ "proxy": { "type": 1, "addedLater": [1, 2] } }""");
        using var store = CreateStore();

        await store.SaveAsync(UserSettings.Default, TestContext.Current.CancellationToken);

        using var written = JsonDocument.Parse(File.ReadAllBytes(_path));
        using var expected = JsonDocument.Parse("[1, 2]");
        var addedLater = written.RootElement.GetProperty("proxy").GetProperty("addedLater");
        Assert.True(JsonElement.DeepEquals(expected.RootElement, addedLater));
    }

    // The file has the same format as the file that version 1.0.14 writes, with two differences. The proxy is
    // an object instead of null, which is what that version writes after a proxy setting has changed. The
    // member that isn't a setting, updateChannel, comes last. The file is UTF-8 without a byte order mark.
    [Fact]
    public async Task SaveAsync_FileOf1014SavedUnchanged_WritesTheSameFormatWithTheMemberThatIsNotASettingLast()
    {
        var expected = """
            {
              "telemetryEnabled": true,
              "diagnosticLevel": 0,
              "updateCheckEnabled": true,
              "theme": 2,
              "proxy": {
                "type": 1,
                "useDefaultCredentials": true,
                "address": null,
                "bypassOnLocal": true,
                "bypassList": null
              },
              "useSystemBrowserForAuthentication": false,
              "customTemplatesEnabled": true,
              "customOptions": null,
              "updateChannel": 0
            }
            """;
        File.WriteAllText(_path, Release1014.ThemeOnlyFile);
        using var store = CreateStore();

        await store.SaveAsync(store.Current, TestContext.Current.CancellationToken);

        Assert.Equal(Encoding.UTF8.GetBytes(expected), File.ReadAllBytes(_path));
    }

    [Fact]
    public async Task SaveAsync_FileIsNotJson_ReplacesIt()
    {
        File.WriteAllText(_path, "not JSON");
        using var store = CreateStore();

        await store.SaveAsync(UserSettings.Default with { Theme = Theme.Dark }, TestContext.Current.CancellationToken);

        Assert.Equal(Release1014.ThemeType.Dark, ReadFileAsVersion1014().Theme);
    }

    [Fact]
    public async Task SaveAsync_DataDirectoryDoesNotExist_CreatesIt()
    {
        var directory = _appData.Combine("Bravo");
        using var store = CreateStore(directory);

        await store.SaveAsync(UserSettings.Default with { Theme = Theme.Dark }, TestContext.Current.CancellationToken);

        Assert.Equal(Release1014.ThemeType.Dark, Release1014.Read(File.ReadAllText(Path.Combine(directory, "usersettings.json")))!.Theme);
    }

    [Fact]
    public async Task SaveAsync_FileExists_ReplacesItAndLeavesNoOtherFile()
    {
        File.WriteAllText(_path, Release1014.EverythingChangedFile);
        using var store = CreateStore();

        await store.SaveAsync(UserSettings.Default, TestContext.Current.CancellationToken);

        Assert.Equal(Release1014.ThemeType.Auto, ReadFileAsVersion1014().Theme);
        Assert.Equal([_path], Directory.GetFiles(_appData.Path));
    }

    [Fact]
    public async Task SaveAsync_Settings_RaisesChangedAfterTheyBecomeCurrent()
    {
        using var store = CreateStore();
        var settings = UserSettings.Default with { Theme = Theme.Dark };
        UserSettings? currentWhenRaised = null;
        store.Changed += (_, _) => currentWhenRaised = store.Current;

        await store.SaveAsync(settings, TestContext.Current.CancellationToken);

        Assert.Same(settings, currentWhenRaised);
    }

    // A handler that fails must not make a successful save look like a failed one.
    [Fact]
    public async Task SaveAsync_ChangedHandlerThrows_SavesLogsAnErrorAndCallsTheOtherHandlers()
    {
        using var store = CreateStore();
        var settings = UserSettings.Default with { Theme = Theme.Dark };
        var failure = new InvalidOperationException("The handler failed.");
        var raised = 0;
        store.Changed += (_, _) => throw failure;
        store.Changed += (_, _) => raised++;

        await store.SaveAsync(settings, TestContext.Current.CancellationToken);

        var record = Assert.Single(_logger.Records);
        Assert.Same(settings, store.Current);
        Assert.Equal(1, raised);
        Assert.Equal((LogLevel.Error, ChangedHandlerFailedEventId), (record.Level, record.EventId.Id));
        Assert.Same(failure, record.Exception);
    }

    // Another process, such as antivirus software, has the file open while the first attempt runs.
    [Fact]
    public async Task SaveAsync_FileIsOpenInAnotherProcessForAMoment_SavesOnTheNextAttempt()
    {
        File.WriteAllText(_path, Release1014.ThemeOnlyFile);
        using var store = CreateStore();
        var open = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.None);

        var save = store.SaveAsync(UserSettings.Default with { Theme = Theme.Light }, TestContext.Current.CancellationToken);
        await open.DisposeAsync();
        _time.Advance(s_retryDelay);
        await save;

        Assert.Equal(Release1014.ThemeType.Light, ReadFileAsVersion1014().Theme);
    }

    [Fact]
    public async Task SaveAsync_FileIsOpenInAnotherProcessAtEveryAttempt_ThrowsAndLeavesTheFileUnchanged()
    {
        File.WriteAllText(_path, Release1014.ThemeOnlyFile);
        using var store = CreateStore();

        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var exception = await Assert.ThrowsAsync<BravoException>(
                () => SaveWithRetriesAsync(store, UserSettings.Default with { Theme = Theme.Light }));

            Assert.IsType<UnauthorizedAccessException>(exception.InnerException);
        }

        Assert.Equal(Release1014.ThemeOnlyFile, File.ReadAllText(_path));
        Assert.Equal([_path], Directory.GetFiles(_appData.Path));
    }

    [Fact]
    public async Task SaveAsync_FileCannotBeWritten_ThrowsSettingsSaveFailedAndLogsAWarning()
    {
        using var store = CreateStoreThatCannotSave();

        var exception = await Assert.ThrowsAsync<BravoException>(
            () => SaveWithRetriesAsync(store, UserSettings.Default with { Theme = Theme.Dark }));

        var record = Assert.Single(_logger.Records);
        Assert.Equal(ErrorCode.SettingsSaveFailed, exception.Code);
        Assert.Equal((LogLevel.Warning, SaveFailedEventId), (record.Level, record.EventId.Id));
        Assert.IsType<IOException>(record.Exception, exactMatch: false);
    }

    [Fact]
    public async Task SaveAsync_FileCannotBeWritten_KeepsTheSettingsAndDoesNotRaiseChanged()
    {
        using var store = CreateStoreThatCannotSave();
        var raised = 0;
        store.Changed += (_, _) => raised++;

        await Assert.ThrowsAsync<BravoException>(
            () => SaveWithRetriesAsync(store, UserSettings.Default with { Theme = Theme.Dark }));

        Assert.Equal(UserSettings.Default, store.Current);
        Assert.Equal(0, raised);
    }

    private FileUserSettingsStore CreateStore(string? appDataDirectory = null)
    {
        var environment = new BravoHostEnvironment
        {
            EnvironmentName = "Development",
            ApplicationVersion = "1.1.0",
            ContentRootPath = AppContext.BaseDirectory,
            AppDataDirectory = appDataDirectory ?? _appData.Path,
        };

        return new FileUserSettingsStore(environment, _installation, _time, _logger);
    }

    private Release1014.Settings ReadFileAsVersion1014()
    {
        return Release1014.Read(File.ReadAllText(_path))!;
    }

    // A file already has the data directory path, so the directory can't be created and no attempt to write
    // the settings file succeeds.
    private FileUserSettingsStore CreateStoreThatCannotSave()
    {
        var notADirectory = _appData.Combine("Bravo");
        File.WriteAllText(notADirectory, string.Empty);

        return CreateStore(notADirectory);
    }

    // The store waits on the fake clock after each failed attempt, so advance the clock until the save
    // completes. The limit is far above the number of attempts, so a save that never completes fails the test
    // instead of hanging it.
    private async Task SaveWithRetriesAsync(FileUserSettingsStore store, UserSettings settings)
    {
        var save = store.SaveAsync(settings, TestContext.Current.CancellationToken);
        for (var advance = 0; advance < 1000 && !save.IsCompleted; advance++)
        {
            _time.Advance(s_retryDelay);
            await Task.Yield();
        }

        Assert.True(save.IsCompleted, "The save didn't complete after the retry delays elapsed.");
        await save;
    }
}
