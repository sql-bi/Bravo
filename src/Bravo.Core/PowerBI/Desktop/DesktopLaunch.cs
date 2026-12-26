using System.Collections.Generic;
using System.Linq;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Represents a launch of Power BI Desktop that opens a file.
/// </summary>
/// <param name="ProcessId">
/// The ID of the process that the system started, or <see langword="null"/> if the system didn't return one.
/// </param>
internal sealed record DesktopLaunch(int? ProcessId)
{
    /// <summary>
    /// Returns the processes that can have the file open, among the Power BI Desktop processes that are running. If the
    /// one that the system started isn't among them, it may have handed the file over to another process, so this
    /// returns all those that weren't running before the launch.
    /// </summary>
    public IReadOnlyList<int> SelectProcesses(IReadOnlyList<int> processIds, IReadOnlyList<int> earlierProcessIds)
    {
        return ProcessId is { } processId && processIds.Contains(processId)
            ? [processId]
            : [.. processIds.Except(earlierProcessIds)];
    }
}
