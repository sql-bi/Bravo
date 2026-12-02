using Windows.Win32;

namespace Bravo.Platform.Windows.Interop;

internal static class ForegroundInterop
{
    /// <summary>
    /// Calls <c>AllowSetForegroundWindow</c>: allows the process <paramref name="processId"/> to call
    /// <c>SetForegroundWindow</c>.
    /// </summary>
    /// <returns>
    /// <see langword="false"/> when the calling process is not allowed to set the foreground window itself.
    /// </returns>
    public static bool TryAllowSetForeground(int processId)
    {
        return PInvoke.AllowSetForegroundWindow((uint)processId);
    }
}
