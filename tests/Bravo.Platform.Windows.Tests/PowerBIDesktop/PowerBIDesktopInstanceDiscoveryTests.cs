using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using Bravo.Platform.Windows.PowerBIDesktop;
using Bravo.Platform.Windows.PowerBIDesktop.Interop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIDesktop;

public sealed class PowerBIDesktopInstanceDiscoveryTests
{
    private const int Session = 3;

    private static readonly DateTime s_start = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Match_DesktopWithAnEngineThatListens_ReturnsItsEngineItsPortAndItsIPv4Address()
    {
        TcpListenerEntry[] listeners = [new(200, IPAddress.Loopback, 51000), new(200, IPAddress.IPv6Loopback, 51000)];

        var instances = PowerBIDesktopInstanceDiscovery.Match([Desktop(100)], [Engine(200, parent: 100)], listeners);

        var instance = Assert.Single(instances);
        Assert.Equal(new PowerBIDesktopInstance { ProcessId = 100, EngineProcessId = 200, Port = 51000, Address = IPAddress.Loopback }, instance);
    }

    [Fact]
    public void Match_SeveralDesktops_ReturnsEachWithItsOwnEngine()
    {
        ProcessDetails[] desktops = [Desktop(100), Desktop(101)];
        ProcessDetails[] engines = [Engine(200, parent: 100), Engine(201, parent: 101)];
        TcpListenerEntry[] listeners = [new(200, IPAddress.Loopback, 51000), new(201, IPAddress.Loopback, 52000)];

        var instances = PowerBIDesktopInstanceDiscovery.Match(desktops, engines, listeners);

        PowerBIDesktopInstance[] expected =
        [
            new() { ProcessId = 100, EngineProcessId = 200, Port = 51000, Address = IPAddress.Loopback },
            new() { ProcessId = 101, EngineProcessId = 201, Port = 52000, Address = IPAddress.Loopback },
        ];
        Assert.Equal(expected, instances);
    }

    // Power BI Desktop has no engine yet while it starts.
    [Fact]
    public void Match_DesktopWithoutAnEngine_ReturnsItWithoutEngineAndPort()
    {
        TcpListenerEntry[] listeners = [new(200, IPAddress.Loopback, 51000)];

        var instances = PowerBIDesktopInstanceDiscovery.Match([Desktop(100)], [Engine(200, parent: 999)], listeners);

        Assert.Equal(new PowerBIDesktopInstance { ProcessId = 100 }, Assert.Single(instances));
    }

    [Fact]
    public void Match_DesktopWithTwoEngines_TakesNeither()
    {
        ProcessDetails[] engines = [Engine(200, parent: 100), Engine(201, parent: 100)];
        TcpListenerEntry[] listeners = [new(200, IPAddress.Loopback, 51000), new(201, IPAddress.Loopback, 52000)];

        var instances = PowerBIDesktopInstanceDiscovery.Match([Desktop(100)], engines, listeners);

        Assert.Equal(new PowerBIDesktopInstance { ProcessId = 100 }, Assert.Single(instances));
    }

    // The process ID of a Power BI Desktop that exited, given by Windows to a new one: the engine of the first
    // still has that ID as its parent.
    [Fact]
    public void Match_EngineThatStartedBeforeTheDesktopWithTheIdOfItsParent_IsNotItsEngine()
    {
        ProcessDetails[] desktops = [Desktop(100) with { StartTime = s_start.AddMinutes(10) }];
        ProcessDetails[] engines = [Engine(200, parent: 100) with { StartTime = s_start }];

        var instances = PowerBIDesktopInstanceDiscovery.Match(desktops, engines, []);

        Assert.Null(Assert.Single(instances).EngineProcessId);
    }

    [Fact]
    public void Match_StartTimeThatCannotBeRead_TakesTheEngineByItsParentAlone()
    {
        ProcessDetails[] desktops = [Desktop(100) with { StartTime = null }];

        var instances = PowerBIDesktopInstanceDiscovery.Match(desktops, [Engine(200, parent: 100)], []);

        Assert.Equal(200, Assert.Single(instances).EngineProcessId);
    }

    [Fact]
    public void Match_EngineThatDoesNotListenYet_ReturnsItWithoutPort()
    {
        TcpListenerEntry[] listeners = [new(300, IPAddress.Loopback, 51000)];

        var instances = PowerBIDesktopInstanceDiscovery.Match([Desktop(100)], [Engine(200, parent: 100)], listeners);

        Assert.Equal(new PowerBIDesktopInstance { ProcessId = 100, EngineProcessId = 200 }, Assert.Single(instances));
    }

    [Fact]
    public void Match_EngineWithListenersOutsideTheLoopbackAddresses_IgnoresThem()
    {
        TcpListenerEntry[] listeners =
        [
            new(200, IPAddress.Any, 50000),
            new(200, IPAddress.Parse("192.168.1.10"), 50001),
            new(200, IPAddress.IPv6Loopback, 51000),
        ];

        var instances = PowerBIDesktopInstanceDiscovery.Match([Desktop(100)], [Engine(200, parent: 100)], listeners);

        var instance = Assert.Single(instances);
        Assert.Equal(51000, instance.Port);
        Assert.Equal(IPAddress.IPv6Loopback, instance.Address);
    }

    // The IPv6 listener comes first in the list: the address does not depend on the order.
    [Fact]
    public void Match_EngineThatListensOnBothLoopbackAddresses_TakesTheIPv4One()
    {
        TcpListenerEntry[] listeners = [new(200, IPAddress.IPv6Loopback, 51000), new(200, IPAddress.Loopback, 51000)];

        var instances = PowerBIDesktopInstanceDiscovery.Match([Desktop(100)], [Engine(200, parent: 100)], listeners);

        Assert.Equal(IPAddress.Loopback, Assert.Single(instances).Address);
    }

    [Fact]
    public void Match_EngineWithSeveralLoopbackPorts_TakesTheLowest()
    {
        TcpListenerEntry[] listeners =
        [
            new(200, IPAddress.IPv6Loopback, 50000),
            new(200, IPAddress.Loopback, 52000),
            new(200, IPAddress.Loopback, 51000),
        ];

        var instances = PowerBIDesktopInstanceDiscovery.Match([Desktop(100)], [Engine(200, parent: 100)], listeners);

        Assert.Equal(50000, Assert.Single(instances).Port);
    }

    [Fact]
    public void SelectProcesses_DesktopsOfTheSession_ReturnsThemAndTheirEngines()
    {
        ProcessEntry[] entries =
        [
            new(4, ParentProcessId: 0, "System"),
            new(100, ParentProcessId: 1, "PBIDesktop.exe"),
            new(101, ParentProcessId: 1, "pbidesktop.EXE"),
            new(200, ParentProcessId: 100, "msmdsrv.exe"),
            new(201, ParentProcessId: 101, "MSMDSRV.exe"),
            new(300, ParentProcessId: 100, "CefSharp.BrowserSubprocess.exe"),
        ];
        var sessions = new Dictionary<int, int> { [100] = Session, [101] = Session };

        var (desktops, engines) = PowerBIDesktopInstanceDiscovery.SelectProcesses(entries, sessions, Session);

        Assert.Equal([100, 101], desktops.Select(entry => entry.ProcessId));
        Assert.Equal([200, 201], engines.Select(entry => entry.ProcessId));
    }

    // On a Remote Desktop Session Host, each user runs Power BI Desktop in a session of their own.
    [Fact]
    public void SelectProcesses_DesktopOfAnotherSession_IsLeftOutWithItsEngine()
    {
        ProcessEntry[] entries =
        [
            new(100, ParentProcessId: 1, "PBIDesktop.exe"),
            new(101, ParentProcessId: 2, "PBIDesktop.exe"),
            new(200, ParentProcessId: 100, "msmdsrv.exe"),
            new(201, ParentProcessId: 101, "msmdsrv.exe"),
        ];
        var sessions = new Dictionary<int, int> { [100] = Session, [101] = Session + 1 };

        var (desktops, engines) = PowerBIDesktopInstanceDiscovery.SelectProcesses(entries, sessions, Session);

        Assert.Equal([100], desktops.Select(entry => entry.ProcessId));
        Assert.Equal([200], engines.Select(entry => entry.ProcessId));
    }

    // Discover reads the sessions before the Toolhelp snapshot: a Power BI Desktop that started in between has none.
    [Fact]
    public void SelectProcesses_DesktopWithoutASession_IsLeftOutWithItsEngine()
    {
        ProcessEntry[] entries = [new(100, ParentProcessId: 1, "PBIDesktop.exe"), new(200, ParentProcessId: 100, "msmdsrv.exe")];

        var (desktops, engines) = PowerBIDesktopInstanceDiscovery.SelectProcesses(entries, new Dictionary<int, int>(), Session);

        Assert.Empty(desktops);
        Assert.Empty(engines);
    }

    [Fact]
    public void ReadSnapshot_SnapshotThatFails_ThrowsItsWin32Exception()
    {
        var error = new Win32Exception(1450);
        Func<int> read = () => throw new InvalidOperationException("Snapshot", error);

        var exception = Assert.Throws<Win32Exception>(() => PowerBIDesktopInstanceDiscovery.ReadSnapshot(read));

        Assert.Same(error, exception);
    }

    [Fact]
    public void ReadSnapshot_InvalidOperationWithoutAWin32Error_IsNotChanged()
    {
        Func<int> read = () => throw new InvalidOperationException("Exited");

        Assert.Throws<InvalidOperationException>(() => PowerBIDesktopInstanceDiscovery.ReadSnapshot(read));
    }

    private static ProcessDetails Desktop(int processId)
    {
        return new ProcessDetails(processId, ParentProcessId: 1, s_start);
    }

    private static ProcessDetails Engine(int processId, int parent)
    {
        return new ProcessDetails(processId, parent, s_start.AddSeconds(5));
    }
}
