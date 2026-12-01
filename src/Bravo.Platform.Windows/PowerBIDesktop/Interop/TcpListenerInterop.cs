using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.IpHelper;

namespace Bravo.Platform.Windows.PowerBIDesktop.Interop;

internal static class TcpListenerInterop
{
    // The table can grow between the call that returns its size and the call that fills the buffer, which then
    // fails with ERROR_INSUFFICIENT_BUFFER and returns the new size.
    private const int MaxAttempts = 5;

    // The table starts with the number of its rows, a DWORD. The rows follow, each a whole number of DWORDs.
    private const int HeaderSize = 4;

    // MIB_TCPROW_OWNER_PID: dwState, dwLocalAddr, dwLocalPort, dwRemoteAddr, dwRemotePort, dwOwningPid.
    // https://learn.microsoft.com/windows/win32/api/tcpmib/ns-tcpmib-mib_tcprow_owner_pid
    private const int IPv4RowSize = 24;

    // MIB_TCP6ROW_OWNER_PID: ucLocalAddr[16], dwLocalScopeId, dwLocalPort, ucRemoteAddr[16], dwRemoteScopeId,
    // dwRemotePort, dwState, dwOwningPid.
    // https://learn.microsoft.com/windows/win32/api/tcpmib/ns-tcpmib-mib_tcp6row_owner_pid
    private const int IPv6RowSize = 56;

    // The table of the listeners (TCP_TABLE_OWNER_PID_LISTENER) is read, and the state of a row is ignored. A
    // reader of the table of all the endpoints must keep the rows in the LISTEN state, and some Windows builds
    // report another state for a socket that listens: https://github.com/dotnet/runtime/issues/136672
    /// <summary>
    /// Lists the TCP endpoints, IPv4 and IPv6, on which the processes of the computer listen for connections.
    /// </summary>
    /// <exception cref="Win32Exception">Windows could not read the TCP table.</exception>
    public static List<TcpListenerEntry> GetListeners()
    {
        var listeners = new List<TcpListenerEntry>();
        listeners.AddRange(ParseIPv4Table(ReadTable(AddressFamily.InterNetwork)));
        listeners.AddRange(ParseIPv6Table(ReadTable(AddressFamily.InterNetworkV6)));

        return listeners;
    }

    internal static List<TcpListenerEntry> ParseIPv4Table(ReadOnlySpan<byte> table)
    {
        var listeners = new List<TcpListenerEntry>();
        for (var index = 0; index < CountRows(table, IPv4RowSize); index++)
        {
            var row = table.Slice(HeaderSize + (index * IPv4RowSize), IPv4RowSize);
            var address = new IPAddress(row.Slice(4, 4));
            var processId = BinaryPrimitives.ReadInt32LittleEndian(row[20..]);
            listeners.Add(new TcpListenerEntry(processId, address, ReadPort(row[8..])));
        }

        return listeners;
    }

    internal static List<TcpListenerEntry> ParseIPv6Table(ReadOnlySpan<byte> table)
    {
        var listeners = new List<TcpListenerEntry>();
        for (var index = 0; index < CountRows(table, IPv6RowSize); index++)
        {
            var row = table.Slice(HeaderSize + (index * IPv6RowSize), IPv6RowSize);
            var scopeId = BinaryPrimitives.ReadUInt32LittleEndian(row[16..]);
            var address = new IPAddress(row[..16], scopeId);
            var processId = BinaryPrimitives.ReadInt32LittleEndian(row[52..]);
            listeners.Add(new TcpListenerEntry(processId, address, ReadPort(row[20..])));
        }

        return listeners;
    }

    // The number of rows that the table says it has, limited to the rows that the buffer holds.
    private static int CountRows(ReadOnlySpan<byte> table, int rowSize)
    {
        if (table.Length < HeaderSize)
        {
            return 0;
        }

        var declared = BinaryPrimitives.ReadUInt32LittleEndian(table);
        var available = (table.Length - HeaderSize) / rowSize;

        return (int)Math.Min(declared, (uint)available);
    }

    // A port is the first two bytes of its DWORD, in network byte order.
    private static int ReadPort(ReadOnlySpan<byte> field)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(field);
    }

    private static byte[] ReadTable(AddressFamily family)
    {
        var size = 0u;
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var table = new byte[size];
            var error = (WIN32_ERROR)PInvoke.GetExtendedTcpTable(
                table,
                ref size,
                bOrder: false,
                (uint)family,
                TCP_TABLE_CLASS.TCP_TABLE_OWNER_PID_LISTENER,
                Reserved: 0);

            if (error == WIN32_ERROR.NO_ERROR)
            {
                return table;
            }

            if (error != WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER)
            {
                throw new Win32Exception((int)error);
            }
        }

        throw new Win32Exception((int)WIN32_ERROR.ERROR_INSUFFICIENT_BUFFER);
    }
}
