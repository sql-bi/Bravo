using Microsoft.Win32.SafeHandles;
using Windows.Win32;

namespace Bravo.Platform.Windows.Interop;

internal static class NamedPipeInterop
{
    /// <summary>
    /// Gets the ID of the server process of a named pipe from the handle of a connected client.
    /// </summary>
    public static bool TryGetServerProcessId(SafePipeHandle pipe, out int processId)
    {
        var found = PInvoke.GetNamedPipeServerProcessId(pipe, out var serverProcessId);
        processId = (int)serverProcessId;
        return found;
    }
}
