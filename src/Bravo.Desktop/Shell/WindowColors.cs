using System;
using System.Drawing;
using Bravo.Core.Settings;

namespace Bravo.Desktop.Shell;

/// <summary>
/// The colors of the main window for a theme: whether its title bar is dark, and the background color that
/// the window shows until the web UI has loaded.
/// </summary>
internal sealed record WindowColors
{
    // Each background is the background color of the web UI in that color scheme, so the window does not flash
    // another color before the web UI is rendered. The values are @window-back-color and
    // @window-back-color-dark in web/css/colors.less: change them together.
    public static WindowColors Light { get; } = new() { IsDark = false, Background = Color.FromArgb(0xF3, 0xF3, 0xF3) };

    public static WindowColors Dark { get; } = new() { IsDark = true, Background = Color.FromArgb(0x20, 0x20, 0x20) };

    public required bool IsDark { get; init; }

    public required Color Background { get; init; }

    /// <summary>
    /// Returns the colors for <paramref name="theme"/>.
    /// </summary>
    /// <remarks>
    /// <see cref="Theme.Auto"/> follows <paramref name="isSystemDark"/>, the app mode of Windows
    /// (<see cref="ISystemAppMode"/>).
    /// </remarks>
    public static WindowColors For(Theme theme, bool isSystemDark)
    {
        return theme switch
        {
            Theme.Light => Light,
            Theme.Dark => Dark,
            Theme.Auto => isSystemDark ? Dark : Light,
            _ => throw new ArgumentOutOfRangeException(nameof(theme), theme, "No colors for the theme."),
        };
    }
}
