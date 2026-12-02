using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Settings;
using Bravo.Core.Updates;
using Microsoft.Extensions.Logging;

namespace Bravo.Platform.Windows.Settings;

/// <summary>
/// Stores the user settings in a JSON file, the same file that 1.0.x reads and writes.
/// </summary>
/// <remarks>
/// The file is read once, on first access, and replaced as a whole on every change. If the file does not exist,
/// the settings are the defaults, except for telemetry, which takes the choice that the installer recorded. A
/// file that cannot be read is treated as missing: it is left as it is, and the next save overwrites it.
/// </remarks>
public sealed partial class FileUserSettingsStore : IUserSettingsStore, IDisposable
{
    private readonly string _path;
    private readonly IInstallationReader _installationReader;
    private readonly FileReplacer _replacer;
    private readonly ILogger<FileUserSettingsStore> _logger;
    private readonly Lazy<Snapshot> _read;

    // Serializes saves within this process. There is deliberately no lock across processes: if a 1.0.x and a
    // 1.1.x run at the same time, each one writes the whole file and the last write wins.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile Snapshot? _replaced;

    public FileUserSettingsStore(
        string path,
        IInstallationReader installationReader,
        FileReplacer replacer,
        ILogger<FileUserSettingsStore> logger)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        _path = path;
        _installationReader = installationReader;
        _replacer = replacer;
        _logger = logger;
        _read = new Lazy<Snapshot>(Read);
    }

    public event EventHandler? Changed;

    public UserSettings Current => Latest.Settings;

    /// <summary>
    /// <see langword="true"/> if the file exists but could not be read or parsed: the settings then started from
    /// the defaults.
    /// </summary>
    public bool ReadFailed => _read.Value.ReadFailed;

    private Snapshot Latest => _replaced ?? _read.Value;

    public async Task ReplaceAsync(UserSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var document = Latest.Document.WithSettings(settings);
            try
            {
                await _replacer.ReplaceAsync(_path, document.ToUtf8Bytes(), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                LogSaveFailed(exception, _path);
                throw new BravoException(ErrorCode.SettingsSaveFailed, "The settings could not be saved.", exception);
            }

            _replaced = new Snapshot(document, settings);
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _gate.Dispose();
    }

    private Snapshot Read()
    {
        // The first access normally happens at host startup, outside any HTTP request, where there may be no
        // current Activity. Starting one here ensures that the log record of a failed read has a trace ID. If
        // the first access happens inside a request, this Activity is a child of the Activity of the request
        // and shares its trace ID.
        using var activity = new Activity("Bravo.ReadSettings").Start();

        try
        {
            var document = UserSettingsDocument.Parse(File.ReadAllText(_path));
            return new Snapshot(document, document.ToSettings());
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return ReadWithoutFile();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            LogReadFailed(exception, _path);
            return ReadWithoutFile() with { ReadFailed = true };
        }
    }

    private Snapshot ReadWithoutFile()
    {
        var telemetryEnabled = _installationReader.ReadTelemetryEnabled() ?? UserSettings.Default.TelemetryEnabled;
        var settings = UserSettings.Default with { TelemetryEnabled = telemetryEnabled };

        return new Snapshot(new UserSettingsDocument(), settings);
    }

    /// <summary>
    /// The settings together with the document that they were read from or last saved as.
    /// </summary>
    /// <remarks>
    /// <paramref name="Document"/> is kept so that the next save writes back the members of the file that this
    /// version does not know.
    /// </remarks>
    private sealed record Snapshot(UserSettingsDocument Document, UserSettings Settings, bool ReadFailed = false);
}
