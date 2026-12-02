using System;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;

namespace Bravo.Desktop.Interop;

// This class calls documented functions only. Do not add a function that Windows exports by ordinal alone: such a
// function has no documented contract.
internal static class ColorModeInterop
{
    /// <summary>
    /// The value of the dark mode window attribute on Windows 10 before version 2004 (20H1).
    /// </summary>
    /// <remarks>
    /// Microsoft does not document it.
    /// </remarks>
    private const DWMWINDOWATTRIBUTE UseImmersiveDarkModeBefore2004 = (DWMWINDOWATTRIBUTE)19;

    /// <summary>
    /// Whether Windows redraws the title bar of a visible window by itself after <see cref="TryUseDarkFrame"/>.
    /// </summary>
    /// <remarks>
    /// Windows 11 does. Windows 10 keeps drawing the previous title bar until the activation of the window changes:
    /// there the caller calls <see cref="RedrawFrame"/>.
    /// </remarks>
    public static bool RedrawsFrameItself => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    /// <summary>
    /// Asks the Desktop Window Manager to draw the frame of a window, title bar included, in the dark mode
    /// colors or in the light mode colors.
    /// </summary>
    /// <returns>
    /// <see langword="false"/> if this Windows version supports neither value of the attribute: the frame keeps its
    /// colors.
    /// </returns>
    public static unsafe bool TryUseDarkFrame(nint windowHandle, bool isDark)
    {
        var window = (HWND)windowHandle;
        BOOL value = isDark;
        var size = (uint)sizeof(BOOL);

        // Microsoft documents DWMWA_USE_IMMERSIVE_DARK_MODE from Windows 11 build 22000:
        // https://learn.microsoft.com/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute
        // Windows 10 is not documented. It accepts the same value from version 2004, and the value 19 before.
        // Qt sets the attribute with the same two values, in the same order:
        // https://github.com/qt/qtbase/blob/dev/src/plugins/platforms/windows/qwindowswindow.cpp
        var result = PInvoke.DwmSetWindowAttribute(window, DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &value, size);
        if (result.Failed)
        {
            result = PInvoke.DwmSetWindowAttribute(window, UseImmersiveDarkModeBefore2004, &value, size);
        }

        return result.Succeeded;
    }

    /// <summary>
    /// Makes Windows redraw the title bar of a window that belongs to the calling thread.
    /// </summary>
    /// <remarks>
    /// Windows redraws the title bar when the window processes <c>WM_NCACTIVATE</c>: the window is sent the message
    /// for the opposite of <paramref name="isActive"/>, its activation state, and then for
    /// <paramref name="isActive"/>, so its title bar ends up drawn for its real state.
    /// </remarks>
    public static void RedrawFrame(nint windowHandle, bool isActive)
    {
        // Electron uses the same Windows 10 workaround: it toggles the non-client active state to force a redraw.
        // https://github.com/electron/electron/blob/main/shell/browser/ui/win/electron_desktop_window_tree_host_win.cc
        var window = (HWND)windowHandle;
        _ = PInvoke.SendMessage(window, PInvoke.WM_NCACTIVATE, ToParameter(!isActive), default);
        _ = PInvoke.SendMessage(window, PInvoke.WM_NCACTIVATE, ToParameter(isActive), default);
    }

    /// <summary>
    /// Returns whether <paramref name="message"/> is <c>WM_SETTINGCHANGE</c>, which every top-level window
    /// receives when a system setting changes, the app mode included.
    /// </summary>
    public static bool IsSettingChange(int message)
    {
        return message == PInvoke.WM_SETTINGCHANGE;
    }

    private static WPARAM ToParameter(bool value)
    {
        return new WPARAM(value ? 1u : 0u);
    }
}
