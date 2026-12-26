using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Bravo.Platform.Windows.AnalysisServices;

// This folder is meant to be reused in other applications, so don't make it depend on the rest of Bravo.
/// <summary>
/// Represents an instance of Analysis Services that is running on this computer and accepts connections.
/// </summary>
/// <param name="Type">The type of instance, which depends on the program that started it.</param>
/// <param name="ProcessId">The ID of the instance's process.</param>
/// <param name="ParentProcessId">
/// The process ID of the program that started the instance, or <see langword="null"/> if that program has exited.
/// </param>
/// <param name="SessionId">The ID of the instance's Windows session. A Windows service runs in session 0.</param>
/// <param name="Port">The TCP port that the instance listens on.</param>
/// <param name="WindowTitle">
/// The main window title of the program that started the instance. It's empty if there's no window.
/// </param>
internal sealed record AnalysisServicesInstance(
    AnalysisServicesInstanceType Type,
    int ProcessId,
    int? ParentProcessId,
    int SessionId,
    int Port,
    string WindowTitle)
{
    public static IReadOnlyList<AnalysisServicesInstance> GetInstances()
    {
        return GetInstances(processName: "msmdsrv");
    }

    internal static IReadOnlyList<AnalysisServicesInstance> GetInstances(string processName)
    {
        // This snapshot keeps the name and the session of every process, even of those that exit in the meantime.
        var processes = Process.GetProcesses().ToDictionary(process => process.Id);
        var instances = new List<AnalysisServicesInstance>();

        foreach (var process in processes.Values.Where(process => process.ProcessName == processName))
        {
            // An instance that has just started doesn't accept connections yet.
            if (process.GetListeningPort() is not { } port)
            {
                continue;
            }

            var parent = FindParent(process, processes);
            var type = GetInstanceType(parent?.ProcessName);
            var windowTitle = parent?.MainWindowTitle ?? "";

            instances.Add(new AnalysisServicesInstance(
                type,
                process.Id,
                parent?.Id,
                process.SessionId,
                port,
                windowTitle));
        }

        return instances;
    }

    internal static AnalysisServicesInstanceType GetInstanceType(string? parentProcessName)
    {
        return parentProcessName switch
        {
            "PBIDesktop" => AnalysisServicesInstanceType.PowerBIDesktop,
            "RSHostingService" => AnalysisServicesInstanceType.PowerBIReportServer,
            "services" => AnalysisServicesInstanceType.WindowsService,
            "devenv" => AnalysisServicesInstanceType.VisualStudio,
            _ => AnalysisServicesInstanceType.Unknown,
        };
    }

    /// <summary>
    /// Returns the program that started an instance, or <see langword="null"/> if it has exited. Windows can give the
    /// ID of a program that has exited to a new process, but Power BI Desktop and its instance exit together, so this
    /// method doesn't check for that.
    /// </summary>
    private static Process? FindParent(Process process, Dictionary<int, Process> processes)
    {
        return process.GetParentId() is { } parentId ? processes.GetValueOrDefault(parentId) : null;
    }
}
