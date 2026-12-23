using System.Collections.Generic;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Finds the instances of Power BI Desktop that the user is running.
/// </summary>
internal interface IDesktopInstanceDiscovery
{
    /// <summary>
    /// Returns the instances whose engine already accepts connections. One that has just started isn't among them.
    /// </summary>
    IReadOnlyList<DesktopInstance> GetInstances();
}
