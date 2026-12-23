using System;
using System.IO;
using System.Threading;

namespace Bravo.Core.Settings;

/// <summary>
/// The file that holds the user's settings.
/// </summary>
internal sealed class UserSettingsFile
{
    private const int MaxSaveAttempts = 5;

    private static readonly TimeSpan s_retryDelay = TimeSpan.FromMilliseconds(100);

    private readonly string _backupPath;
    private readonly DataFolder _dataFolder;
    private readonly Lock _lock = new();
    private readonly string _path;

    public UserSettingsFile(DataFolder dataFolder)
    {
        _dataFolder = dataFolder;
        _path = dataFolder.GetPath("usersettings.json");
        _backupPath = dataFolder.GetPath("usersettings.backup.json");
    }

    /// <summary>
    /// Reads the settings, using the default for any value that can't be read. If the content isn't valid, keeps a
    /// backup of it, because the next save replaces the file.
    /// </summary>
    public UserSettingsReadResult Read()
    {
        lock (_lock)
        {
            if (!File.Exists(_path))
            {
                return new UserSettingsReadResult(UserSettings.Default);
            }

            try
            {
                var result = UserSettingsSerializer.Deserialize(File.ReadAllText(_path));
                if (result.HasError)
                {
                    // If the copy fails, the catch block below reports that the file can't be read. The page then
                    // never saves, so it can't overwrite the only copy of the user's settings.
                    File.Copy(_path, _backupPath, overwrite: true);
                }

                return result;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return new UserSettingsReadResult(UserSettings.Default, UserSettingsException.ReadFailed(exception));
            }
        }
    }

    public Result<UserSettingsException> Save(UserSettings settings)
    {
        var json = UserSettingsSerializer.Serialize(settings);

        lock (_lock)
        {
            var result = Write(json);
            for (var attempt = 2; attempt <= MaxSaveAttempts && !result.IsSuccess; attempt++)
            {
                // Another program, such as antivirus software, can briefly have the file open.
                Thread.Sleep(s_retryDelay);
                result = Write(json);
            }

            return result;
        }
    }

    private Result<UserSettingsException> Write(string json)
    {
        try
        {
            _dataFolder.Create();
            File.WriteAllText(_path, json);

            return Result.Success;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return UserSettingsException.SaveFailed(exception);
        }
    }
}
