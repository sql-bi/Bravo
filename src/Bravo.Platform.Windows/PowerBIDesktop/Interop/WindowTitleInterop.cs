using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Bravo.Platform.Windows.PowerBIDesktop.Interop;

internal static class WindowTitleInterop
{
    /// <summary>
    /// Returns the title of the main window of a process: its first top-level window, from the top of the
    /// Z order, that is visible, has no owner and has a title.
    /// </summary>
    /// <returns><see langword="null"/> if the process has no such window.</returns>
    public static string? GetMainWindowTitle(int processId)
    {
        // Process.MainWindowTitle takes the first visible unowned window even when its title is empty: an untitled
        // window above the main window of Power BI Desktop would leave the report without a name.

        string? title = null;

        // EnumWindows also returns false when the callback stops the enumeration.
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

                // false stops the enumeration.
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

        // GetWindowText on a window of another process returns the caption that Windows stores and sends no
        // WM_GETTEXT, so it does not block on a UI thread that does not respond:
        // https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-getwindowtextw#remarks
        // The buffer has one more character for the terminating null that GetWindowText writes.
        var buffer = new char[length + 1];
        var copied = PInvoke.GetWindowText(window, buffer);

        return new string(buffer, 0, copied);
    }
}
