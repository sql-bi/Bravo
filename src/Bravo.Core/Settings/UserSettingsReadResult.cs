namespace Bravo.Core.Settings;

/// <summary>
/// Represents the result of reading the user's settings. If there's an error, the settings that couldn't be read have
/// their default values.
/// </summary>
internal sealed record UserSettingsReadResult(UserSettings Settings, Error? Error = null);
