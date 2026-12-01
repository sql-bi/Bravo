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
    // The process names of Power BI Desktop, in the build of the installer and in the build of the Microsoft
    // Store, and of the Analysis Services engine that it starts as a child process.
    private const string DesktopProcessName = "PBIDesktop";
    private const string EngineProcessName = "msmdsrv";

    public static ImmutableArray<PowerBIDesktopInstance> Discover()
    {
        var entries = ProcessInterop.GetProcesses();
        var desktopIds = entries.Where(entry => HasName(entry, DesktopProcessName)).Select(entry => entry.ProcessId);
        var sessions = ReadSessionIds(desktopIds);
        var processes = SelectProcesses(entries, sessions, ReadCurrentSessionId())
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

    // ProcessIdToSessionId needs the right to query the process, which Windows can refuse, as for the process of
    // another user on a Remote Desktop Session Host:
    // https://learn.microsoft.com/windows/win32/api/processthreadsapi/nf-processthreadsapi-processidtosessionid
    // The sessions of those processes are read from one list: Process.GetProcessesByName reads all the processes
    // of the computer once, with their sessions, and opens none. Process.SessionId of a process from
    // Process.GetProcessById would read that list again for each process. A process that has exited is left out.
    private static Dictionary<int, int> ReadSessionIds(IEnumerable<int> processIds)
    {
        var sessions = new Dictionary<int, int>();
        var refused = new HashSet<int>();
        foreach (var processId in processIds)
        {
            if (ProcessInterop.GetSessionId(processId) is int sessionId)
            {
                sessions.Add(processId, sessionId);
            }
            else
            {
                refused.Add(processId);
            }
        }

        if (refused.Count == 0)
        {
            return sessions;
        }

        foreach (var process in Process.GetProcessesByName(DesktopProcessName))
        {
            using (process)
            {
                if (refused.Contains(process.Id))
                {
                    sessions.Add(process.Id, process.SessionId);
                }
            }
        }

        return sessions;
    }

    // Process.SessionId needs no right on the process, but reads all the processes of the computer: it is only
    // the fallback.
    private static int ReadCurrentSessionId()
    {
        if (ProcessInterop.GetSessionId(Environment.ProcessId) is int sessionId)
        {
            return sessionId;
        }

        using var current = Process.GetCurrentProcess();

        return current.SessionId;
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
