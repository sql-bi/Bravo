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
        using var current = Process.GetCurrentProcess();
        var processes = ProcessInterop.GetProcesses()
            .Select(Describe)
            .OfType<ProcessDetails>()
            .ToList();
        var listeners = TcpListenerInterop.GetListeners();

        return
        [
            .. Match(processes, listeners, ReadSessionId(current))
                .Select(instance => instance with { ReportName = ReadReportName(instance.ProcessId) }),
        ];
    }

    /// <summary>
    /// Finds the instances among <paramref name="processes"/>: each <c>PBIDesktop</c> process of the session
    /// <paramref name="sessionId"/>, with its engine and the port of the engine. The report name is not set.
    /// </summary>
    internal static List<PowerBIDesktopInstance> Match(
        IReadOnlyList<ProcessDetails> processes,
        IReadOnlyList<TcpListenerEntry> listeners,
        int sessionId)
    {
        var instances = new List<PowerBIDesktopInstance>();
        foreach (var desktop in processes.Where(process => IsNamed(process.Name, DesktopProcessName) && process.SessionId == sessionId))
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

    private static bool IsNamed(string name, string expected)
    {
        return string.Equals(name, expected, StringComparison.OrdinalIgnoreCase);
    }

    // Returns null for a process that is neither Power BI Desktop nor an engine, and for one that has exited
    // since the snapshot.
    private static ProcessDetails? Describe(ProcessEntry entry)
    {
        var name = Path.GetFileNameWithoutExtension(entry.ImageName);
        var isDesktop = IsNamed(name, DesktopProcessName);
        if (!isDesktop && !IsNamed(name, EngineProcessName))
        {
            return null;
        }

        try
        {
            using var process = Process.GetProcessById(entry.ProcessId);
            int? sessionId = isDesktop ? ReadSessionId(process) : null;

            return new ProcessDetails(entry.ProcessId, entry.ParentProcessId, name, sessionId, ReadStartTime(process));
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    // ProcessIdToSessionId answers for one process alone, and Windows refuses it for some processes that the
    // caller has no right to query. Process.SessionId answers for every process, and to do so it reads all the
    // processes and threads of the computer at each call: it is the fallback.
    private static int ReadSessionId(Process process)
    {
        return ProcessInterop.GetSessionId(process.Id) ?? process.SessionId;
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
