using System;
using System.Collections.Generic;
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
    public void Match_DesktopWithAnEngineThatListens_ReturnsItsEngineAndPort()
    {
        ProcessDetails[] processes = [Desktop(100), Engine(200, parent: 100)];
        TcpListenerEntry[] listeners = [new(200, IPAddress.Loopback, 51000), new(200, IPAddress.IPv6Loopback, 51000)];

        var instances = PowerBIDesktopInstanceDiscovery.Match(processes, listeners);

        var instance = Assert.Single(instances);
        Assert.Equal(new PowerBIDesktopInstance { ProcessId = 100, EngineProcessId = 200, Port = 51000 }, instance);
    }

    [Fact]
    public void Match_SeveralDesktops_ReturnsEachWithItsOwnEngine()
    {
        ProcessDetails[] processes = [Desktop(100), Desktop(101), Engine(200, parent: 100), Engine(201, parent: 101)];
        TcpListenerEntry[] listeners = [new(200, IPAddress.Loopback, 51000), new(201, IPAddress.Loopback, 52000)];

        var instances = PowerBIDesktopInstanceDiscovery.Match(processes, listeners);

        PowerBIDesktopInstance[] expected =
        [
            new() { ProcessId = 100, EngineProcessId = 200, Port = 51000 },
            new() { ProcessId = 101, EngineProcessId = 201, Port = 52000 },
        ];
        Assert.Equal(expected, instances);
    }

    // A report with a live connection has no local model, and Power BI Desktop starts no engine for it.
    [Fact]
    public void Match_DesktopWithoutAnEngine_ReturnsItWithoutEngineAndPort()
    {
        ProcessDetails[] processes = [Desktop(100), Engine(200, parent: 999)];
        TcpListenerEntry[] listeners = [new(200, IPAddress.Loopback, 51000)];

        var instances = PowerBIDesktopInstanceDiscovery.Match(processes, listeners);

        Assert.Equal(new PowerBIDesktopInstance { ProcessId = 100 }, Assert.Single(instances));
    }

    [Fact]
    public void Match_DesktopWithTwoEngines_TakesNeither()
    {
        ProcessDetails[] processes = [Desktop(100), Engine(200, parent: 100), Engine(201, parent: 100)];
        TcpListenerEntry[] listeners = [new(200, IPAddress.Loopback, 51000), new(201, IPAddress.Loopback, 52000)];

        var instances = PowerBIDesktopInstanceDiscovery.Match(processes, listeners);

        Assert.Equal(new PowerBIDesktopInstance { ProcessId = 100 }, Assert.Single(instances));
    }

    // The process ID of a Power BI Desktop that exited, given by Windows to a new one: the engine of the first
    // still has that ID as its parent.
    [Fact]
    public void Match_EngineThatStartedBeforeTheDesktopWithTheIdOfItsParent_IsNotItsEngine()
    {
        ProcessDetails[] processes =
        [
            Desktop(100) with { StartTime = s_start.AddMinutes(10) },
            Engine(200, parent: 100) with { StartTime = s_start },
        ];

        var instances = PowerBIDesktopInstanceDiscovery.Match(processes, []);

        Assert.Null(Assert.Single(instances).EngineProcessId);
    }

    [Fact]
    public void Match_StartTimeThatCannotBeRead_TakesTheEngineByItsParentAlone()
    {
        ProcessDetails[] processes = [Desktop(100) with { StartTime = null }, Engine(200, parent: 100)];

        var instances = PowerBIDesktopInstanceDiscovery.Match(processes, []);

        Assert.Equal(200, Assert.Single(instances).EngineProcessId);
    }

    [Fact]
    public void Match_EngineThatDoesNotListenYet_ReturnsItWithoutPort()
    {
        ProcessDetails[] processes = [Desktop(100), Engine(200, parent: 100)];
        TcpListenerEntry[] listeners = [new(300, IPAddress.Loopback, 51000)];

        var instances = PowerBIDesktopInstanceDiscovery.Match(processes, listeners);

        Assert.Equal(new PowerBIDesktopInstance { ProcessId = 100, EngineProcessId = 200 }, Assert.Single(instances));
    }

    [Fact]
    public void Match_EngineWithListenersOutsideTheLoopbackAddresses_IgnoresThem()
    {
        ProcessDetails[] processes = [Desktop(100), Engine(200, parent: 100)];
        TcpListenerEntry[] listeners =
        [
            new(200, IPAddress.Any, 50000),
            new(200, IPAddress.Parse("192.168.1.10"), 50001),
            new(200, IPAddress.IPv6Loopback, 51000),
        ];

        var instances = PowerBIDesktopInstanceDiscovery.Match(processes, listeners);

        Assert.Equal(51000, Assert.Single(instances).Port);
    }

    [Fact]
    public void Match_EngineWithSeveralLoopbackPorts_TakesTheLowest()
    {
        ProcessDetails[] processes = [Desktop(100), Engine(200, parent: 100)];
        TcpListenerEntry[] listeners =
        [
            new(200, IPAddress.IPv6Loopback, 50000),
            new(200, IPAddress.Loopback, 52000),
            new(200, IPAddress.Loopback, 51000),
        ];

        var instances = PowerBIDesktopInstanceDiscovery.Match(processes, listeners);

        Assert.Equal(50000, Assert.Single(instances).Port);
    }

    [Fact]
    public void Match_ProcessNamesInAnotherCase_AreRecognized()
    {
        ProcessDetails[] processes =
        [
            Desktop(100) with { Name = "pbidesktop" },
            Engine(200, parent: 100) with { Name = "MSMDSRV" },
        ];

        var instances = PowerBIDesktopInstanceDiscovery.Match(processes, []);

        Assert.Equal(200, Assert.Single(instances).EngineProcessId);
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

        var selected = PowerBIDesktopInstanceDiscovery.SelectProcesses(entries, sessions, Session);

        Assert.Equal([100, 101, 200, 201], selected.Select(entry => entry.ProcessId));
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

        var selected = PowerBIDesktopInstanceDiscovery.SelectProcesses(entries, sessions, Session);

        Assert.Equal([100, 200], selected.Select(entry => entry.ProcessId));
    }

    // A process whose session is unknown has exited since the snapshot.
    [Fact]
    public void SelectProcesses_DesktopWithoutASession_IsLeftOutWithItsEngine()
    {
        ProcessEntry[] entries = [new(100, ParentProcessId: 1, "PBIDesktop.exe"), new(200, ParentProcessId: 100, "msmdsrv.exe")];

        var selected = PowerBIDesktopInstanceDiscovery.SelectProcesses(entries, new Dictionary<int, int>(), Session);

        Assert.Empty(selected);
    }

    private static ProcessDetails Desktop(int processId)
    {
        return new ProcessDetails(processId, ParentProcessId: 1, "PBIDesktop", s_start);
    }

    private static ProcessDetails Engine(int processId, int parent)
    {
        return new ProcessDetails(processId, parent, "msmdsrv", s_start.AddSeconds(5));
    }
}
