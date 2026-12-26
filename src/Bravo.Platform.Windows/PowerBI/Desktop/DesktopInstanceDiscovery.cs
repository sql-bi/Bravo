using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.AnalysisServices;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

internal sealed class DesktopInstanceDiscovery : IDesktopInstanceDiscovery
{
    // Reading the session ID takes as long as listing every process, and it never changes.
    private readonly int _sessionId = GetCurrentSessionId();

    public IReadOnlyList<DesktopInstance> GetInstances()
    {
        return SelectInstances(AnalysisServicesInstance.GetInstances(), _sessionId);
    }

    public IReadOnlyList<int> GetProcessIds()
    {
        return [.. Process
            .GetProcessesByName("PBIDesktop")
            .Where(process => process.SessionId == _sessionId)
            .Select(process => process.Id)];
    }

    internal static IReadOnlyList<DesktopInstance> SelectInstances(
        IReadOnlyList<AnalysisServicesInstance> instances,
        int sessionId)
    {
        // On a Remote Desktop server, the other sessions belong to other users.
        return [.. instances
            .Where(instance => instance.Type == AnalysisServicesInstanceType.PowerBIDesktop)
            .Where(instance => instance.SessionId == sessionId)
            .Select(instance => new DesktopInstance(
                instance.ParentProcessId!.Value,
                instance.ProcessId,
                instance.Port,
                instance.WindowTitle))];
    }

    private static int GetCurrentSessionId()
    {
        using var bravo = Process.GetCurrentProcess();

        return bravo.SessionId;
    }
}
