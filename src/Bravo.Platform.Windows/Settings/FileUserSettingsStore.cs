using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Hosting;
using Bravo.Core.Settings;
using Microsoft.Extensions.Logging;

namespace Bravo.Platform.Windows.Settings;

/// <summary>
/// A user settings store backed by the <c>usersettings.json</c> file in the data directory.
/// </summary>
/// <remarks>
/// The constructor reads the file, and every save replaces it. If the file doesn't exist, the settings are the
/// defaults, except for telemetry, which is the choice that the installer recorded. A file that can't be read
/// is treated in the same way and isn't changed until the next save, which overwrites it. Both the read and
/// the save retry when another process has the file open.
/// </remarks>
public sealed partial class FileUserSettingsStore : IUserSettingsStore, IDisposable
{
    private const string FileName = "usersettings.json";

    // Another process, such as antivirus software, can have the file open for a moment.
    private const int Attempts = 5;
    private static readonly TimeSpan s_retryDelay = TimeSpan.FromMilliseconds(100);

    private readonly string _directory;
    private readonly string _path;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<FileUserSettingsStore> _logger;

    // Only one save runs at a time in this process. There's no lock across processes. If two versions of the
    // application run at the same time, each one writes the whole file and the last write wins.
    private readonly SemaphoreSlim _saveLock = new(1, 1);
    private volatile Snapshot _snapshot;

    public FileUserSettingsStore(
        BravoHostEnvironment environment,
        IInstallationReader installationReader,
        TimeProvider timeProvider,
        ILogger<FileUserSettingsStore> logger)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(installationReader);

        _directory = environment.AppDataDirectory;
        _path = Path.Combine(_directory, FileName);
        _timeProvider = timeProvider;
        _logger = logger;

        try
        {
            var document = UserSettingsDocument.Parse(ReadFile());
            var invalidMembers = new List<string>();
            _snapshot = new Snapshot(document, document.ToSettings(invalidMembers));
            if (invalidMembers.Count > 0)
            {
                Log.InvalidMembers(_logger, _path, string.Join(", ", invalidMembers));
            }

            return;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // The user has no settings file yet.
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.ReadFailed(_logger, exception, _path);
            ReadFailed = true;
        }

        // The defaults, with the telemetry choice that the user made during installation.
        var telemetryEnabled = installationReader.ReadTelemetryEnabled() ?? UserSettings.Default.TelemetryEnabled;
        _snapshot = new Snapshot(new UserSettingsDocument(), UserSettings.Default with { TelemetryEnabled = telemetryEnabled });
    }

    public event EventHandler? Changed;

    public UserSettings Current => _snapshot.Settings;

    /// <summary>
    /// Gets a value that indicates whether the file exists but couldn't be read or parsed, so the settings
    /// started as the defaults.
    /// </summary>
    public bool ReadFailed { get; }

    public async Task SaveAsync(UserSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await _saveLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = _snapshot.Document.WithSettings(settings);
            try
            {
                await ReplaceFileAsync(document.ToUtf8Bytes(), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.SaveFailed(_logger, exception, _path);
                throw new BravoException(ErrorCode.SettingsSaveFailed, "The settings could not be saved.", exception);
            }

            _snapshot = new Snapshot(document, settings);
        }
        finally
        {
            _saveLock.Release();
        }

        OnChanged();
    }

    public void Dispose()
    {
        _saveLock.Dispose();
    }

    // Reads the settings file on the calling thread, which is the startup thread. A failed attempt is retried
    // after a delay, unless the file doesn't exist.
    private string ReadFile()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllText(_path);
            }
            catch (Exception exception) when (attempt < Attempts
                && exception is (IOException or UnauthorizedAccessException)
                    and not (FileNotFoundException or DirectoryNotFoundException))
            {
                Thread.Sleep(s_retryDelay);
            }
        }
    }

    // The save succeeded, so an exception from a handler must not reach the caller of SaveAsync or keep the
    // other handlers from running.
    private void OnChanged()
    {
        foreach (var handler in Changed?.GetInvocationList() ?? [])
        {
            try
            {
                ((EventHandler)handler)(this, EventArgs.Empty);
            }
            catch (Exception exception)
            {
                Log.ChangedHandlerFailed(_logger, exception);
            }
        }
    }

    // Writes the content to a temporary file in the same directory, flushes it to disk, and then moves it over
    // the settings file. A reader therefore gets either the previous content or the new content, never a
    // partially written file.
    private async Task ReplaceFileAsync(byte[] content, CancellationToken cancellationToken)
    {
        var temporaryPath = _path + ".tmp";
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(_directory);
                    using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        stream.Write(content);
                        stream.Flush(flushToDisk: true);
                    }

                    File.Move(temporaryPath, _path, overwrite: true);
                    return;
                }
                catch (Exception exception) when (attempt < Attempts && exception is IOException or UnauthorizedAccessException)
                {
                    await Task.Delay(s_retryDelay, _timeProvider, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch
        {
            DeleteTemporaryFile(temporaryPath);
            throw;
        }
    }

    private static void DeleteTemporaryFile(string temporaryPath)
    {
        try
        {
            File.Delete(temporaryPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The next save overwrites the temporary file.
        }
    }

    // The document is kept with the settings so that the next save writes back the members of the file that
    // aren't settings.
    private sealed record Snapshot(UserSettingsDocument Document, UserSettings Settings);

    private static partial class Log
    {
        [LoggerMessage(
            EventId = 1,
            Level = LogLevel.Warning,
            Message = "Failed to read the settings file '{Path}'. The default settings are in use, and the next save will overwrite the file.")]
        public static partial void ReadFailed(ILogger logger, Exception exception, string path);

        [LoggerMessage(
            EventId = 2,
            Level = LogLevel.Warning,
            Message = "Failed to save the settings file '{Path}'. The settings are unchanged.")]
        public static partial void SaveFailed(ILogger logger, Exception exception, string path);

        [LoggerMessage(
            EventId = 3,
            Level = LogLevel.Warning,
            Message = "The settings file '{Path}' has members that aren't valid: {Members}. Their settings have the default values, and the next save will overwrite the file.")]
        public static partial void InvalidMembers(ILogger logger, string path, string members);

        [LoggerMessage(
            EventId = 4,
            Level = LogLevel.Error,
            Message = "A handler of the Changed event failed. The settings were saved.")]
        public static partial void ChangedHandlerFailed(ILogger logger, Exception exception);
    }
}
