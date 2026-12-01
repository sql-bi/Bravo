using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using Bravo.Platform.Windows.PowerBIDesktop.Interop;

namespace Bravo.Platform.Windows.PowerBIDesktop;

internal static class PowerBIDesktopInstanceDiscovery
{
    private const string DesktopProcessName = "PBIDesktop";
    private const string EngineProcessName = "msmdsrv";

    public static ImmutableArray<PowerBIDesktopInstance> Discover()
    {
        using var current = Process.GetCurrentProcess();
        var entries = ProcessInterop.GetProcesses();
        var processes = SelectProcesses(entries, ReadDesktopSessions(), current.SessionId)
            .Select(Describe)
            .OfType<ProcessDetails>()
            .ToList();
        var listeners = TcpListenerInterop.GetListeners();

        return
        [
            .. Match(processes, listeners)
                .Select(instance => instance with { ReportName = ReadReportName(instance.ProcessId) }),
        ];
    }

    /// <summary>
    /// Returns the <c>PBIDesktop</c> processes of the session <paramref name="sessionId"/> among
    /// <paramref name="entries"/>, followed by the <c>msmdsrv</c> processes whose parent is one of them.
    /// <paramref name="sessions"/> maps the ID of a <c>PBIDesktop</c> process to its session; a process that it
    /// does not contain is left out.
    /// </summary>
    internal static List<ProcessEntry> SelectProcesses(
        IReadOnlyList<ProcessEntry> entries,
        Dictionary<int, int> sessions,
        int sessionId)
    {
        var desktops = entries
            .Where(entry => HasName(entry, DesktopProcessName))
            .Where(entry => sessions.TryGetValue(entry.ProcessId, out var session) && session == sessionId)
            .ToList();
        var desktopIds = desktops.Select(desktop => desktop.ProcessId).ToHashSet();
        var engines = entries.Where(entry => HasName(entry, EngineProcessName) && desktopIds.Contains(entry.ParentProcessId));

        return [.. desktops, .. engines];
    }

    /// <summary>
    /// Finds the instances among <paramref name="processes"/>: each <c>PBIDesktop</c> process, with its engine
    /// and the port of the engine. The report name is not set.
    /// </summary>
    internal static List<PowerBIDesktopInstance> Match(
        IReadOnlyList<ProcessDetails> processes,
        IReadOnlyList<TcpListenerEntry> listeners)
    {
        var instances = new List<PowerBIDesktopInstance>();
        foreach (var desktop in processes.Where(process => IsNamed(process.Name, DesktopProcessName)))
        {
            var engine = FindEngine(processes, desktop);
            var instance = new PowerBIDesktopInstance
            {
                ProcessId = desktop.ProcessId,
                EngineProcessId = engine?.ProcessId,
                Port = engine is null ? null : FindPort(listeners, engine.ProcessId),
            };
            instances.Add(instance);
        }

        return instances;
    }

    // An instance has one engine. With none or with several, no process is taken as the engine: a client could
    // not know which one holds the model of the report.
    private static ProcessDetails? FindEngine(IReadOnlyList<ProcessDetails> processes, ProcessDetails desktop)
    {
        var engines = processes
            .Where(process => IsNamed(process.Name, EngineProcessName) && IsChildOf(process, desktop))
            .Take(2)
            .ToList();

        return engines.Count == 1 ? engines[0] : null;
    }

    // Windows reuses the ID of a process that exited, so the parent ID of a process can name an unrelated process
    // that started later. A parent that started after the child is such a process. When a start time cannot be
    // read, the parent ID alone decides.
    private static bool IsChildOf(ProcessDetails process, ProcessDetails parent)
    {
        if (process.ParentProcessId != parent.ProcessId)
        {
            return false;
        }

        return process.StartTime is null || parent.StartTime is null || parent.StartTime <= process.StartTime;
    }

    // The engine of Power BI Desktop listens on the loopback addresses only, 127.0.0.1 and ::1, on one port. If
    // it ever had two ports, the lowest is taken, so that every call gives the same answer.
    private static int? FindPort(IReadOnlyList<TcpListenerEntry> listeners, int engineProcessId)
    {
        return listeners
            .Where(listener => listener.ProcessId == engineProcessId && IPAddress.IsLoopback(listener.Address))
            .Min(listener => (int?)listener.Port);
    }

    private static bool HasName(ProcessEntry entry, string expected)
    {
        return IsNamed(NameOf(entry), expected);
    }

    private static bool IsNamed(string name, string expected)
    {
        return string.Equals(name, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static string NameOf(ProcessEntry entry)
    {
        return Path.GetFileNameWithoutExtension(entry.ImageName);
    }

    // Returns null for a process that has exited since the snapshot.
    private static ProcessDetails? Describe(ProcessEntry entry)
    {
        try
        {
            using var process = Process.GetProcessById(entry.ProcessId);

            return new ProcessDetails(entry.ProcessId, entry.ParentProcessId, NameOf(entry), ReadStartTime(process));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    // Process.GetProcessesByName reads one NtQuerySystemInformation(SystemProcessInformation) snapshot, which has
    // the session of every process and opens none, so it also covers the processes of other users.
    // Process.SessionId then returns the cached value; on a Process from Process.GetProcessById it would read a new
    // snapshot.
    private static Dictionary<int, int> ReadDesktopSessions()
    {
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

    // Process.StartTime opens the process, which Windows can refuse, as for a process of another user. The time
    // is compared in UTC: a local time repeats one hour when daylight saving time ends.
    private static DateTime? ReadStartTime(Process process)
    {
        try
        {
            return process.StartTime.ToUniversalTime();
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? ReadReportName(int processId)
    {
        var title = WindowTitleInterop.GetMainWindowTitle(processId);

        return PowerBIDesktopWindowTitle.GetReportName(title);
    }
}
