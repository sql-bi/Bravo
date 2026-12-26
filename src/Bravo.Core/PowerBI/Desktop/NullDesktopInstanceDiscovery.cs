using System.Collections.Generic;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// An implementation of <see cref="IDesktopInstanceDiscovery"/> that finds no instances. Use it on Linux, in tests, and
/// wherever Power BI Desktop must be ignored.
/// </summary>
internal sealed class NullDesktopInstanceDiscovery : IDesktopInstanceDiscovery
{
    public IReadOnlyList<DesktopInstance> GetInstances()
    {
        return [];
    }

    public IReadOnlyList<int> GetProcessIds()
    {
        return [];
    }
}
