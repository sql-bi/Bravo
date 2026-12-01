namespace Bravo.Core.Settings;

// The OpenAPI document has the summary of an enum type but not the summaries of its members, so the summary of the
// type describes each value.
/// <summary>
/// The color theme of the application. <c>Auto</c> follows the app mode of Windows, light or dark. <c>Light</c>
/// and <c>Dark</c> set the theme whatever the app mode is.
/// </summary>
public enum Theme
{
    /// <summary>
    /// The theme of the system.
    /// </summary>
    Auto,

    Light,

    Dark,
}
