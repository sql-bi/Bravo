using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Diagnostics.ToolHelp;

namespace Bravo.Platform.Windows.PowerBIDesktop.Interop;

internal static class ProcessInterop
{
    // A Toolhelp snapshot gives the parent of every process in one call and opens no process, so it also lists
    // the processes that the caller has no right to open, such as an elevated one.
    // https://learn.microsoft.com/windows/win32/toolhelp/taking-a-snapshot-and-viewing-processes
    /// <summary>
    /// Lists the processes that are running on the computer, in every session.
    /// </summary>
    /// <exception cref="Win32Exception">Windows could not list the processes.</exception>
    public static unsafe List<ProcessEntry> GetProcesses()
    {
        using var snapshot = PInvoke.CreateToolhelp32Snapshot_SafeHandle(CREATE_TOOLHELP_SNAPSHOT_FLAGS.TH32CS_SNAPPROCESS, 0);
        if (snapshot.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        var processes = new List<ProcessEntry>();
        var entry = new PROCESSENTRY32W { dwSize = (uint)sizeof(PROCESSENTRY32W) };
        var hasEntry = PInvoke.Process32FirstW(snapshot, ref entry);
        while (hasEntry)
        {
            var imageName = entry.szExeFile.ToString();
            processes.Add(new ProcessEntry((int)entry.th32ProcessID, (int)entry.th32ParentProcessID, imageName));
            hasEntry = PInvoke.Process32NextW(snapshot, ref entry);
        }

        var error = Marshal.GetLastPInvokeError();
        if (error != (int)WIN32_ERROR.ERROR_NO_MORE_FILES)
        {
            throw new Win32Exception(error);
        }

        return processes;
    }

    /// <summary>
    /// Returns the ID of the Windows session of a process, or <see langword="null"/> if Windows does not tell
    /// it: the process has exited, or the caller has no right to query it.
    /// </summary>
    public static int? GetSessionId(int processId)
    {
        return PInvoke.ProcessIdToSessionId((uint)processId, out var sessionId) ? (int)sessionId : null;
    }
}
