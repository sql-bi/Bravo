namespace Bravo.Core.Settings;

/// <summary>
/// The user's settings, and the error that made Bravo use defaults for some or all of them, if any.
/// </summary>
internal sealed record UserSettingsReadResult(UserSettings Settings, Error? Error = null);
