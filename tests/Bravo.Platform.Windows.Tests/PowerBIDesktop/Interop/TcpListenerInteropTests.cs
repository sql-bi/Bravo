using System;
using System.Net;
using System.Net.Sockets;
using Bravo.Platform.Windows.PowerBIDesktop.Interop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIDesktop.Interop;

public sealed class TcpListenerInteropTests
{
    [Fact]
    public void GetListeners_ProcessThatListensOnTheIPv4Loopback_ListsItsEndpoint()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var listeners = TcpListenerInterop.GetListeners();

        Assert.Contains(new TcpListenerEntry(Environment.ProcessId, IPAddress.Loopback, port), listeners);
    }

    [Fact]
    public void GetListeners_ProcessThatListensOnTheIPv6Loopback_ListsItsEndpoint()
    {
        Assert.SkipUnless(Socket.OSSupportsIPv6, "This computer has no IPv6.");
        using var listener = new TcpListener(IPAddress.IPv6Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var listeners = TcpListenerInterop.GetListeners();

        Assert.Contains(new TcpListenerEntry(Environment.ProcessId, IPAddress.IPv6Loopback, port), listeners);
    }

    [Fact]
    public void GetListeners_PortThatNoLongerListens_IsNotListed()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var listeners = TcpListenerInterop.GetListeners();

        Assert.DoesNotContain(listeners, entry => entry.ProcessId == Environment.ProcessId && entry.Port == port);
    }

    // Two rows of MIB_TCPTABLE_OWNER_PID. The second has the state that some Windows builds report for a socket
    // that listens, 0 in place of 2 (MIB_TCP_STATE_LISTEN).
    [Fact]
    public void ParseIPv4Table_RowsInAnyState_ReturnsTheAddressThePortAndTheProcessOfEach()
    {
        byte[] table =
        [
            2, 0, 0, 0,
            2, 0, 0, 0, 127, 0, 0, 1, 0xD9, 0x64, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x10, 0x8B, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0x00, 0x50, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4, 0, 0, 0,
        ];

        var listeners = TcpListenerInterop.ParseIPv4Table(table);

        TcpListenerEntry[] expected = [new(35600, IPAddress.Loopback, 55652), new(4, IPAddress.Any, 80)];
        Assert.Equal(expected, listeners);
    }

    // One row of MIB_TCP6TABLE_OWNER_PID: the address ::1, the port 55652, the process 35600.
    [Fact]
    public void ParseIPv6Table_Row_ReturnsItsAddressPortAndProcess()
    {
        byte[] table =
        [
            1, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1,
            0, 0, 0, 0,
            0xD9, 0x64, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0,
            0, 0, 0, 0,
            2, 0, 0, 0,
            0x10, 0x8B, 0, 0,
        ];

        var listeners = TcpListenerInterop.ParseIPv6Table(table);

        Assert.Equal([new TcpListenerEntry(35600, IPAddress.IPv6Loopback, 55652)], listeners);
    }

    // The number of rows is the first DWORD of the table. A table that says more rows than its buffer holds
    // returns the rows that are there, and reads nothing past the buffer.
    [Fact]
    public void ParseIPv4Table_FewerRowsThanTheTableSays_ReturnsTheRowsOfTheBuffer()
    {
        byte[] table =
        [
            9, 0, 0, 0,
            2, 0, 0, 0, 127, 0, 0, 1, 0xD9, 0x64, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x10, 0x8B, 0, 0,
            2, 0, 0, 0, 127, 0, 0, 1,
        ];

        var listeners = TcpListenerInterop.ParseIPv4Table(table);

        Assert.Equal([new TcpListenerEntry(35600, IPAddress.Loopback, 55652)], listeners);
    }

    [Fact]
    public void ParseIPv4Table_EmptyBuffer_ReturnsNoRow()
    {
        var listeners = TcpListenerInterop.ParseIPv4Table([]);

        Assert.Empty(listeners);
    }
}
