using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Bravo.Platform.Windows.SingleInstance;

internal static class ForegroundWindow
{
    /// <summary>
    /// Allows the process at the server end of a pipe to bring its window to the foreground.
    /// </summary>
    public static void AllowServer(SafePipeHandle pipe)
    {
        // It's fine if this fails: Windows just flashes the other window's taskbar button.
        if (PInvoke.GetNamedPipeServerProcessId(pipe, out var processId))
        {
            PInvoke.AllowSetForegroundWindow(processId);
        }
    }

    /// <summary>
    /// Brings a window to the foreground, and restores it if it's minimized. If the window has a dialog open, the
    /// dialog gets the focus.
    /// </summary>
    public static void Set(nint handle)
    {
        var window = (HWND)handle;
        if (PInvoke.IsIconic(window))
        {
            PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_RESTORE);
        }

        PInvoke.SetForegroundWindow(PInvoke.GetLastActivePopup(window));
    }
}
