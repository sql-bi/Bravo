using System;
using System.IO;
using System.Text;
using System.Threading;

namespace Bravo.Core.Settings;

/// <summary>
/// Reads and writes the file that holds the user's settings.
/// </summary>
internal sealed class UserSettingsFile
{
    private const string FileName = "usersettings.json";

    private readonly string _backupPath;
    private readonly DataFolder _dataFolder;
    private readonly Lock _lock = new();
    private readonly string _path;

    public UserSettingsFile(DataFolder dataFolder)
    {
        _dataFolder = dataFolder;
        _path = dataFolder.GetPath(FileName);
        _backupPath = dataFolder.GetPath("usersettings.backup.json");
    }

    /// <summary>
    /// Reads the settings, and uses the default for any value that isn't valid. Keeps a backup of an invalid file,
    /// because the next save replaces it.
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
                if (result.Error is not null)
                {
                    // If the copy fails, the catch block below reports that the file can't be read. The page then
                    // never saves, so it can't overwrite the only copy of the user's settings.
                    File.Copy(_path, _backupPath, overwrite: true);
                }

                return result;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return new UserSettingsReadResult(UserSettings.Default, UserSettingsErrors.ReadFailed(exception));
            }
        }
    }

    /// <summary>
    /// Changes some of the settings and keeps the others as they are in the file. Returns an error if the file can't be
    /// opened, because saving could overwrite valid settings.
    /// </summary>
    public Result Update(Func<UserSettings, UserSettings> update)
    {
        lock (_lock)
        {
            var result = Read();

            return result.Error?.Code == UserSettingsErrors.ReadFailedCode
                ? result.Error
                : Save(update(result.Settings));
        }
    }

    public Result Save(UserSettings settings)
    {
        var json = UserSettingsSerializer.Serialize(settings);

        lock (_lock)
        {
            try
            {
                _dataFolder.WriteFile(FileName, Encoding.UTF8.GetBytes(json));

                return Result.Success;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return UserSettingsErrors.SaveFailed(exception);
            }
        }
    }
}
