namespace Bravo.Core.Settings;

// The OpenAPI document doesn't include enum member summaries, so the summary below describes each value.
/// <summary>
/// The application's color theme. <c>Auto</c> follows the Windows app mode, which is light or dark.
/// <c>Light</c> and <c>Dark</c> select that theme regardless of the app mode.
/// </summary>
public enum Theme
{
    // The settings file stores the number, so the numbers must never change.
    Auto = 0,
    Light = 1,
    Dark = 2,
}
