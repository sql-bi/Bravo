using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Bravo.Platform.Windows.PowerBIDesktop.Interop;

namespace Bravo.Platform.Windows.PowerBIDesktop;

internal static class PowerBIDesktopInstanceDiscovery
{
    private const string DesktopProcessName = "PBIDesktop";
    private const string EngineProcessName = "msmdsrv";

    public static ImmutableArray<PowerBIDesktopInstance> Discover()
    {
        // Without a PBIDesktop process, the process list, the start times and the TCP table are not read.
        var sessions = ReadSnapshot(ReadDesktopSessions);
        if (sessions.Count == 0)
        {
            return [];
        }

        var sessionId = ReadSnapshot(ReadCurrentSession);
        var entries = ProcessInterop.GetProcesses();
        var (desktops, engines) = SelectProcesses(entries, sessions, sessionId);
        var listeners = TcpListenerInterop.GetListeners();
        var instances = Match(DescribeAll(desktops), DescribeAll(engines), listeners);

        return [.. instances.Select(instance => instance with { ReportName = ReadReportName(instance.ProcessId) })];
    }

    /// <summary>
    /// Returns the <c>PBIDesktop</c> processes of the session <paramref name="sessionId"/> among
    /// <paramref name="entries"/>, and the <c>msmdsrv</c> processes whose parent is one of them.
    /// </summary>
    /// <remarks>
    /// <paramref name="sessions"/> maps the ID of a <c>PBIDesktop</c> process to its session; a process that it
    /// does not contain is left out.
    /// </remarks>
    internal static (List<ProcessEntry> Desktops, List<ProcessEntry> Engines) SelectProcesses(
        IReadOnlyList<ProcessEntry> entries,
        Dictionary<int, int> sessions,
        int sessionId)
    {
        var desktops = entries
            .Where(entry => HasName(entry, DesktopProcessName))
            .Where(entry => sessions.TryGetValue(entry.ProcessId, out var session) && session == sessionId)
            .ToList();
        var desktopIds = desktops.Select(desktop => desktop.ProcessId).ToHashSet();
        var engines = entries
            .Where(entry => HasName(entry, EngineProcessName))
            .Where(entry => desktopIds.Contains(entry.ParentProcessId))
            .ToList();

        return (desktops, engines);
    }

    /// <summary>
    /// Returns an instance for each of <paramref name="desktops"/>, with its engine among
    /// <paramref name="engines"/> and the port of the engine.
    /// </summary>
    /// <remarks>
    /// The report name is not set.
    /// </remarks>
    internal static List<PowerBIDesktopInstance> Match(
        IReadOnlyList<ProcessDetails> desktops,
        IReadOnlyList<ProcessDetails> engines,
        IReadOnlyList<TcpListenerEntry> listeners)
    {
        var instances = new List<PowerBIDesktopInstance>();
        foreach (var desktop in desktops)
        {
            var engine = FindEngine(engines, desktop);
            var listener = engine is null ? null : FindListener(listeners, engine.ProcessId);
            var instance = new PowerBIDesktopInstance
            {
                ProcessId = desktop.ProcessId,
                EngineProcessId = engine?.ProcessId,
                Port = listener?.Port,
                Address = listener?.Address,
            };
            instances.Add(instance);
        }

        return instances;
    }

    /// <summary>
    /// Returns the only <c>msmdsrv</c> child of <paramref name="desktop"/>.
    /// </summary>
    /// <returns>
    /// <see langword="null"/> with no child, and with two or more: the one that holds the model is then unknown.
    /// </returns>
    private static ProcessDetails? FindEngine(IReadOnlyList<ProcessDetails> engines, ProcessDetails desktop)
    {
        var children = engines
            .Where(engine => IsChildOf(engine, desktop))
            .Take(2)
            .ToList();

        return children.Count == 1 ? children[0] : null;
    }

    private static bool IsChildOf(ProcessDetails process, ProcessDetails parent)
    {
        if (process.ParentProcessId != parent.ProcessId)
        {
            return false;
        }

        // th32ParentProcessID is not updated when the parent exits, and Windows reuses process IDs: a parent that
        // started after the child is an unrelated process. Without both start times, the parent ID alone decides.
        return process.StartTime is null || parent.StartTime is null || parent.StartTime <= process.StartTime;
    }

    /// <summary>
    /// Returns the loopback listener of the engine, or <see langword="null"/> if the engine has none.
    /// </summary>
    private static TcpListenerEntry? FindListener(IReadOnlyList<TcpListenerEntry> listeners, int engineProcessId)
    {
        // The engine listens on 127.0.0.1 and ::1, on one port. With several ports the lowest is taken, so that the
        // result is the same at every call. With both addresses on that port the IPv4 one is taken: the name
        // localhost resolves to ::1 first, so an engine that listens on 127.0.0.1 alone is reached at once only
        // by that address.
        return listeners
            .Where(listener => listener.ProcessId == engineProcessId && IPAddress.IsLoopback(listener.Address))
            .OrderBy(listener => listener.Port)
            .ThenBy(listener => listener.Address.AddressFamily == AddressFamily.InterNetwork ? 0 : 1)
            .Cast<TcpListenerEntry?>()
            .FirstOrDefault();
    }

    private static bool HasName(ProcessEntry entry, string name)
    {
        var imageName = Path.GetFileNameWithoutExtension(entry.ImageName.AsSpan());

        return imageName.Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    private static List<ProcessDetails> DescribeAll(List<ProcessEntry> entries)
    {
        return [.. entries.Select(Describe).OfType<ProcessDetails>()];
    }

    /// <returns><see langword="null"/> when the process exited after the Toolhelp snapshot.</returns>
    private static ProcessDetails? Describe(ProcessEntry entry)
    {
        try
        {
            using var process = Process.GetProcessById(entry.ProcessId);

            return new ProcessDetails(entry.ProcessId, entry.ParentProcessId, ReadStartTime(process));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            // The process exited: Process.GetProcessById throws ArgumentException, and Process.StartTime throws
            // InvalidOperationException.
            return null;
        }
    }

    private static Dictionary<int, int> ReadDesktopSessions()
    {
        // Process.GetProcessesByName reads one NtQuerySystemInformation(SystemProcessInformation) snapshot: the
        // session of every process, other users' included, without opening any. Process.SessionId returns the
        // cached value; on a Process from Process.GetProcessById it reads a new snapshot.
        var sessions = new Dictionary<int, int>();
        foreach (var process in Process.GetProcessesByName(DesktopProcessName))
        {
            using (process)
            {
                sessions.Add(process.Id, process.SessionId);
            }
        }

        return sessions;
    }

    private static int ReadCurrentSession()
    {
        using var current = Process.GetCurrentProcess();

        return current.SessionId;
    }

    internal static T ReadSnapshot<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (InvalidOperationException exception) when (exception.InnerException is Win32Exception error)
        {
            // Process.GetProcessesByName and Process.SessionId read a NtQuerySystemInformation snapshot. When it
            // fails, they throw InvalidOperationException with a Win32Exception as its inner exception
            // (NtProcessInfoHelper in dotnet/runtime). The Win32Exception is thrown in its place:
            // PowerBIDesktopInstance.GetInstances documents it.
            throw error;
        }
    }

    private static DateTime? ReadStartTime(Process process)
    {
        try
        {
            // Process.StartTime is local time, which is ambiguous for one hour when daylight saving time ends; UTC
            // is not.
            return process.StartTime.ToUniversalTime();
        }
        catch (Win32Exception)
        {
            // Process.StartTime throws Win32Exception when OpenProcess is denied, for example for a process of
            // another user.
            return null;
        }
    }

    private static string? ReadReportName(int processId)
    {
        var title = WindowTitleInterop.GetMainWindowTitle(processId);

        return PowerBIDesktopWindowTitle.GetReportName(title);
    }
}
