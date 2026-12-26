using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Opens PBIX files in Power BI Desktop.
/// </summary>
internal sealed class DesktopFileOpener(IDesktopLauncher launcher, IDesktopInstanceDiscovery instanceDiscovery)
{
    private readonly IDesktopInstanceDiscovery _instanceDiscovery = instanceDiscovery;
    private readonly IDesktopLauncher _launcher = launcher;

    public TimeSpan PollingInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets the time limit for opening a file. A large file can take more than four minutes:
    /// https://github.com/sql-bi/Bravo/issues/514
    /// </summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Opens a file and waits until Power BI Desktop has loaded its report. Canceling the call only stops the wait:
    /// Power BI Desktop still loads the file.
    /// </summary>
    public async Task<Result<DesktopReport>> OpenAsync(string path, CancellationToken cancellationToken)
    {
        var earlierProcessIds = _instanceDiscovery.GetProcessIds();
        var launch = _launcher.Launch(path);
        if (!launch.IsSuccess)
        {
            return launch.Error;
        }

        var stopwatch = Stopwatch.StartNew();
        var hasStarted = false;

        while (stopwatch.Elapsed < Timeout)
        {
            var processIds = launch.Value.SelectProcesses(_instanceDiscovery.GetProcessIds(), earlierProcessIds);
            if (hasStarted && processIds.Count == 0)
            {
                return DesktopReportErrors.ReportClosed;
            }

            hasStarted |= processIds.Count > 0;

            if (FindInstance(processIds, path) is { } instance)
            {
                return instance.ToReport(isLoading: false);
            }

            await Task.Delay(PollingInterval, cancellationToken);
        }

        return DesktopReportErrors.OpenTimedOut;
    }

    /// <summary>
    /// Returns the instance that has loaded the file, or <see langword="null"/> if there's none yet.
    /// </summary>
    private DesktopInstance? FindInstance(IReadOnlyList<int> processIds, string path)
    {
        return _instanceDiscovery
            .GetInstances()
            .FirstOrDefault(instance => processIds.Contains(instance.ProcessId) && instance.HasLoaded(path));
    }
}
