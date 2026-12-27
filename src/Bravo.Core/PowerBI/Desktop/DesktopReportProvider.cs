using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.DataModel;
using Dax.Vpax.Tools;

namespace Bravo.Core.PowerBI.Desktop;

internal sealed class DesktopReportProvider(
    IDesktopEngineClient engineClient,
    IDesktopInstanceDiscovery instanceDiscovery)
{
    private readonly IDesktopEngineClient _engineClient = engineClient;
    private readonly IDesktopInstanceDiscovery _instanceDiscovery = instanceDiscovery;

    public async Task<Result<DesktopReport>> FindReportAsync(string server, CancellationToken cancellationToken)
    {
        if (!DesktopInstance.IsEngineAddress(server))
        {
            return DesktopReportErrors.LiveConnection;
        }

        var instance = _instanceDiscovery.GetInstances().SingleOrDefault(instance => instance.Server == server);
        if (instance is null)
        {
            return DesktopReportErrors.ReportClosed;
        }

        return await GetReportAsync(instance, cancellationToken);
    }

    /// <summary>
    /// Returns the name of the report's file without its extension, or an empty string if Power BI Desktop doesn't show
    /// the name.
    /// </summary>
    public Result<string> GetFileName(string reportId)
    {
        var instance = FindInstance(reportId);

        return instance is null ? DesktopReportErrors.ReportClosed : instance.Title.NameWithoutMarker;
    }

    public async Task<Result<Model>> GetModelAsync(string reportId, CancellationToken cancellationToken)
    {
        var content = await ReadAsync(
            reportId,
            instance => _engineClient.GetVpaxContentAsync(instance, cancellationToken));

        return content.IsSuccess
            ? new Model(content.Value.DaxModel, content.Value.TomDatabase)
            : content.Error;
    }

    public async Task<IReadOnlyList<DesktopReport>> GetReportsAsync(CancellationToken cancellationToken)
    {
        var instances = _instanceDiscovery.GetInstances();

        // Ask all of them at once, so that a slow instance doesn't hold up the others.
        return await Task.WhenAll(instances.Select(instance => GetReportAsync(instance, cancellationToken)));
    }

    /// <summary>
    /// Extracts what a VPAX file holds, including the statistics that come from querying the data. This can take
    /// minutes.
    /// </summary>
    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        string reportId,
        CancellationToken cancellationToken)
    {
        return ReadAsync(
            reportId,
            instance => _engineClient.GetVpaxContentWithStatisticsAsync(instance, cancellationToken));
    }

    private DesktopInstance? FindInstance(string reportId)
    {
        return _instanceDiscovery.GetInstances().SingleOrDefault(instance => instance.Id == reportId);
    }

    private async Task<DesktopReport> GetReportAsync(DesktopInstance instance, CancellationToken cancellationToken)
    {
        // The title alone can't tell a report that is loading from one that was never saved.
        var isLoading = instance.Title.MayBeLoading && !await _engineClient.HasModelAsync(instance, cancellationToken);

        return instance.ToReport(isLoading);
    }

    private async Task<Result<T>> ReadAsync<T>(string reportId, Func<DesktopInstance, Task<Result<T>>> read)
        where T : notnull
    {
        var instance = FindInstance(reportId);
        if (instance is null)
        {
            return DesktopReportErrors.ReportClosed;
        }

        var result = await read(instance);

        // When the user closes the report during the read, the engine's error only says that the connection was lost.
        if (!result.IsSuccess && FindInstance(reportId) is null)
        {
            return DesktopReportErrors.ReportClosed;
        }

        return result;
    }
}
