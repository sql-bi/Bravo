using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Provides the reports that are open in Power BI Desktop, and their models.
/// </summary>
internal sealed class DesktopReportProvider(
    IDesktopEngineClient engineClient,
    IDesktopInstanceDiscovery instanceDiscovery)
{
    private readonly IDesktopEngineClient _engineClient = engineClient;
    private readonly IDesktopInstanceDiscovery _instanceDiscovery = instanceDiscovery;

    /// <summary>
    /// Finds the open report whose model is on the specified server.
    /// </summary>
    public async Task<Result<DesktopReport>> FindReportAsync(string server, CancellationToken cancellationToken)
    {
        var instance = _instanceDiscovery.GetInstances().FirstOrDefault(instance => instance.Server == server);
        if (instance is not null)
        {
            return await GetReportAsync(instance, cancellationToken);
        }

        // If a report uses a live connection, Power BI Desktop passes the remote server that hosts its model.
        return DesktopInstance.IsEngineAddress(server)
            ? DesktopReportErrors.ReportClosed
            : DesktopReportErrors.LiveConnection;
    }

    public async Task<Result<Dax.Metadata.Model>> GetDaxModelAsync(string reportId, CancellationToken cancellationToken)
    {
        var instance = _instanceDiscovery.GetInstances().SingleOrDefault(instance => instance.Id == reportId);
        if (instance is null)
        {
            return DesktopReportErrors.ReportClosed;
        }

        return await _engineClient.GetDaxModelAsync(instance, cancellationToken);
    }

    public async Task<IReadOnlyList<DesktopReport>> GetReportsAsync(CancellationToken cancellationToken)
    {
        var instances = _instanceDiscovery.GetInstances();

        // Ask all of them at once, so that a slow instance doesn't hold up the others.
        return await Task.WhenAll(instances.Select(instance => GetReportAsync(instance, cancellationToken)));
    }

    private async Task<DesktopReport> GetReportAsync(DesktopInstance instance, CancellationToken cancellationToken)
    {
        var title = instance.Title;
        var name = title.ReportName.Length > 0 ? title.ReportName : instance.Server;
        // The title alone can't tell a report that is loading from one that was never saved.
        var isLoading = title.MayBeLoading && !await _engineClient.HasModelAsync(instance, cancellationToken);

        return new DesktopReport(instance.Id, name, isLoading);
    }
}
