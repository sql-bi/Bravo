using System.Collections.Generic;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Finds no instances. Use it where Power BI Desktop can't run or must be ignored, such as on Linux and in tests.
/// </summary>
internal sealed class NullDesktopInstanceDiscovery : IDesktopInstanceDiscovery
{
    public IReadOnlyList<DesktopInstance> GetInstances()
    {
        return [];
    }
}
