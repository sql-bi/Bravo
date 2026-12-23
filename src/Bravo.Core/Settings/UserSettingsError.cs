namespace Bravo.Core.Settings;

internal enum UserSettingsError
{
    /// <summary>
    /// The settings file can't be opened. Its content may be valid, so don't overwrite it.
    /// </summary>
    ReadFailed,

    /// <summary>
    /// The settings file isn't a JSON object, so all settings have their default values.
    /// </summary>
    InvalidFile,

    /// <summary>
    /// Some values in the settings file are invalid, so those settings have their default values.
    /// </summary>
    InvalidValues,

    /// <summary>
    /// The settings file can't be written.
    /// </summary>
    SaveFailed,
}
