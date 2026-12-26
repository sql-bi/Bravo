using System;
using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.IpHelper;
using Windows.Win32.System.Diagnostics.ToolHelp;

namespace Bravo.Platform.Windows.AnalysisServices;

/// <summary>
/// Provides information about a process that <see cref="Process"/> doesn't expose. These methods don't open the
/// process, so they also work for one that runs as administrator.
/// </summary>
internal static class ProcessExtensions
{
    /// <summary>
    /// Returns the ID of the process that started this one, or <see langword="null"/> if this process has exited. The
    /// parent process may have exited too.
    /// </summary>
    public static int? GetParentId(this Process process)
    {
        using var snapshot = PInvoke.CreateToolhelp32Snapshot_SafeHandle(
            CREATE_TOOLHELP_SNAPSHOT_FLAGS.TH32CS_SNAPPROCESS,
            th32ProcessID: 0);
        if (snapshot.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        var entry = new PROCESSENTRY32W
        {
            dwSize = (uint)Unsafe.SizeOf<PROCESSENTRY32W>(),
        };
        var hasEntry = PInvoke.Process32FirstW(snapshot, ref entry);
        while (hasEntry)
        {
            if (entry.th32ProcessID == process.Id)
            {
                return (int)entry.th32ParentProcessID;
            }

            hasEntry = PInvoke.Process32NextW(snapshot, ref entry);
        }

        return null;
    }

    /// <summary>
    /// Returns the TCP port that the process listens on over IPv4, or <see langword="null"/> if there's none.
    /// </summary>
    public static int? GetListeningPort(this Process process)
    {
        foreach (var listener in GetTcpListeners())
        {
            // Don't check the listener's state. Some builds of Windows report the wrong one for Analysis Services:
            // https://github.com/dotnet/runtime/issues/136672
            if (listener.dwOwningPid == process.Id)
            {
                // Windows returns the port in network byte order.
                return BinaryPrimitives.ReverseEndianness((ushort)listener.dwLocalPort);
            }
        }

        return null;
    }

    private static ReadOnlySpan<MIB_TCPROW_OWNER_PID> GetTcpListeners()
    {
        byte[] table;
        uint size = 0;
        WIN32_ERROR error;

        // The first call only returns the size. The table can grow before the next one.
        do
        {
            table = new byte[size];
            error = (WIN32_ERROR)PInvoke.GetExtendedTcpTable(
                table,
                ref size,
                bOrder: false,
                (uint)AddressFamily.InterNetwork,
                TCP_TABLE_CLASS.TCP_TABLE_OWNER_PID_LISTENER,
                Reserved: 0);
        }
        while (error == WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER);

        if (error != WIN32_ERROR.NO_ERROR)
        {
            throw new Win32Exception((int)error);
        }

        // The table starts with the number of rows.
        var count = MemoryMarshal.Read<int>(table);
        var rows = MemoryMarshal.Cast<byte, MIB_TCPROW_OWNER_PID>(table.AsSpan(sizeof(int)));

        return rows[..count];
    }
}
