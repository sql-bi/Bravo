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
    // GetExtendedTcpTable returns ERROR_INSUFFICIENT_BUFFER and the new size when the table grows between the size
    // query and the read.
    private const int MaxAttempts = 5;

    // MIB_TCPTABLE_OWNER_PID and MIB_TCP6TABLE_OWNER_PID: DWORD dwNumEntries, then the rows, without padding.
    private const int HeaderSize = 4;

    // MIB_TCPROW_OWNER_PID: dwState, dwLocalAddr, dwLocalPort, dwRemoteAddr, dwRemotePort, dwOwningPid.
    // https://learn.microsoft.com/windows/win32/api/tcpmib/ns-tcpmib-mib_tcprow_owner_pid
    private const int IPv4RowSize = 24;

    // MIB_TCP6ROW_OWNER_PID: ucLocalAddr[16], dwLocalScopeId, dwLocalPort, ucRemoteAddr[16], dwRemoteScopeId,
    // dwRemotePort, dwState, dwOwningPid.
    // https://learn.microsoft.com/windows/win32/api/tcpmib/ns-tcpmib-mib_tcp6row_owner_pid
    private const int IPv6RowSize = 56;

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

    /// <summary>
    /// Returns <c>dwNumEntries</c>, capped at the rows that fit in the buffer.
    /// </summary>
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

    private static int ReadPort(ReadOnlySpan<byte> field)
    {
        // dwLocalPort holds the port in its first two bytes, in network byte order.
        return BinaryPrimitives.ReadUInt16BigEndian(field);
    }

    private static byte[] ReadTable(AddressFamily family)
    {
        var size = 0u;
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            // TCP_TABLE_OWNER_PID_LISTENER returns only listening sockets, so dwState is not read.
            // TCP_TABLE_OWNER_PID_ALL would need a filter on MIB_TCP_STATE_LISTEN, and some Windows builds report
            // another state for a listening socket: https://github.com/dotnet/runtime/issues/136672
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
