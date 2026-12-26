using System.Collections.Generic;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Finds the running instances of Power BI Desktop.
/// </summary>
internal interface IDesktopInstanceDiscovery
{
    /// <summary>
    /// Returns the instances whose engine accepts connections. An instance that has just started isn't included.
    /// </summary>
    IReadOnlyList<DesktopInstance> GetInstances();

    /// <summary>
    /// Returns the process IDs of all the instances, including those that have just started.
    /// </summary>
    IReadOnlyList<int> GetProcessIds();
}
