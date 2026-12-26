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
}
