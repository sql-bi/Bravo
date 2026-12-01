using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Bravo.Platform.Windows.PowerBIDesktop.Interop;

internal static class WindowTitleInterop
{
    // Process.MainWindowTitle takes the first visible window without an owner, even when it has no title. This
    // method skips a window without a title, so that such a window above the main window of Power BI Desktop
    // does not leave the report without a name.
    //
    // The titles are read with GetWindowText, which for a window of another process returns the title that
    // Windows keeps and sends no message: the call returns at once even when the UI thread of that process does
    // not respond. Sending WM_GETTEXT would wait for that thread.
    // https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-getwindowtextw#remarks
    /// <summary>
    /// Returns the title of the main window of a process: its first top-level window, from the top of the
    /// Z order, that is visible, has no owner and has a title. Returns <see langword="null"/> if the process has
    /// no such window.
    /// </summary>
    public static string? GetMainWindowTitle(int processId)
    {
        string? title = null;

        // EnumWindows also returns false when the callback ends the enumeration, so its result says nothing.
        _ = PInvoke.EnumWindows(
            (window, parameter) =>
            {
                _ = PInvoke.GetWindowThreadProcessId(window, out var windowProcessId);
                if (windowProcessId != processId || !IsMainWindow(window))
                {
                    return true;
                }

                var text = ReadTitle(window);
                if (text.Length == 0)
                {
                    return true;
                }

                // Returning false ends the enumeration.
                title = text;
                return false;
            },
            0);

        return title;
    }

    private static bool IsMainWindow(HWND window)
    {
        return PInvoke.IsWindowVisible(window) && PInvoke.GetWindow(window, GET_WINDOW_CMD.GW_OWNER) == HWND.Null;
    }

    private static string ReadTitle(HWND window)
    {
        var length = PInvoke.GetWindowTextLength(window);
        if (length <= 0)
        {
            return string.Empty;
        }

        // One more character for the null terminator that GetWindowText writes.
        var buffer = new char[length + 1];
        var copied = PInvoke.GetWindowText(window, buffer);

        return new string(buffer, 0, copied);
    }
}
