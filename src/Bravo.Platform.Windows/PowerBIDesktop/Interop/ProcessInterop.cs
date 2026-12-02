using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Diagnostics.ToolHelp;

namespace Bravo.Platform.Windows.PowerBIDesktop.Interop;

internal static class ProcessInterop
{
    /// <summary>
    /// Lists the processes that are running on the computer, in every session.
    /// </summary>
    /// <exception cref="Win32Exception">Windows could not list the processes.</exception>
    public static unsafe List<ProcessEntry> GetProcesses()
    {
        // CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS) returns every process with th32ParentProcessID in one call
        // and opens none, so it also lists the processes that the caller cannot open, such as elevated ones.
        // https://learn.microsoft.com/windows/win32/toolhelp/taking-a-snapshot-and-viewing-processes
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
}
