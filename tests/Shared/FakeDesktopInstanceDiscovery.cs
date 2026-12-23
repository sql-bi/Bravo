using System.Collections.Generic;
using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Tests.Shared;

internal sealed class FakeDesktopInstanceDiscovery(params DesktopInstance[] instances) : IDesktopInstanceDiscovery
{
    /// <summary>
    /// The instances that are running. A test can replace them, as if the user opened or closed a report.
    /// </summary>
    public IReadOnlyList<DesktopInstance> Instances { get; set; } = instances;

    public IReadOnlyList<DesktopInstance> GetInstances()
    {
        return Instances;
    }
}
