using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Platform.Windows.AnalysisServices;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

internal sealed class DesktopInstanceDiscovery : IDesktopInstanceDiscovery
{
    public IReadOnlyList<DesktopInstance> GetInstances()
    {
        using var bravo = Process.GetCurrentProcess();

        return SelectInstances(AnalysisServicesInstance.GetInstances(), bravo.SessionId);
    }

    internal static IReadOnlyList<DesktopInstance> SelectInstances(
        IReadOnlyList<AnalysisServicesInstance> instances,
        int sessionId)
    {
        // On a Remote Desktop server, the other sessions belong to other users.
        return [.. instances
            .Where(instance => instance.Type == AnalysisServicesInstanceType.PowerBIDesktop)
            .Where(instance => instance.SessionId == sessionId)
            .Select(instance => new DesktopInstance(instance.ProcessId, instance.Port, instance.WindowTitle))];
    }
}
