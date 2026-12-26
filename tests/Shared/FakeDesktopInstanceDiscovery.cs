using System.Collections.Generic;
using System.Linq;
using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Tests.Shared;

internal sealed class FakeDesktopInstanceDiscovery(params DesktopInstance[] instances) : IDesktopInstanceDiscovery
{
    /// <summary>
    /// The instances that are running. A test can replace them, as if the user opened or closed a report.
    /// </summary>
    public IReadOnlyList<DesktopInstance> Instances { get; set; } = instances;

    /// <summary>
    /// The IDs of the processes that have just started, whose engine isn't running yet.
    /// </summary>
    public IReadOnlyList<int> StartingProcessIds { get; set; } = [];

    public IReadOnlyList<DesktopInstance> GetInstances()
    {
        return Instances;
    }

    public IReadOnlyList<int> GetProcessIds()
    {
        return [.. StartingProcessIds, .. Instances.Select(instance => instance.ProcessId)];
    }
}
