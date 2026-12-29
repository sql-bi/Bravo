using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dax.Template.Model;
using Dax.Vpax.Tools;
using Model = Bravo.Core.DataModel.Model;
using TabularModel = Microsoft.AnalysisServices.Tabular.Model;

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
        var content = await RunAsync(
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
        return RunAsync(
            reportId,
            instance => _engineClient.GetVpaxContentWithStatisticsAsync(instance, cancellationToken));
    }

    /// <summary>
    /// Lets the caller change a copy of the report's model, and adds sample rows to the calculated tables among the
    /// changes. Nothing is saved. This can take minutes, so let the user cancel it.
    /// </summary>
    public Task<Result<ModelChanges>> PreviewModelAsync(
        string reportId,
        Func<TabularModel, Result<ModelChanges>> change,
        int rowCount,
        CancellationToken cancellationToken)
    {
        return RunAsync(
            reportId,
            instance => _engineClient.PreviewModelAsync(instance, change, rowCount, cancellationToken));
    }

    public Task<Result<T>> ReadModelAsync<T>(
        string reportId,
        Func<TabularModel, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return RunAsync(
            reportId,
            instance => _engineClient.ReadModelAsync(instance, read, cancellationToken));
    }

    /// <summary>
    /// Reads the data of the report. Large tables can take minutes, so let the user cancel it.
    /// </summary>
    public Task<Result<T>> ReadTablesAsync<T>(
        string reportId,
        Func<IDesktopTableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return RunAsync(
            reportId,
            instance => _engineClient.ReadTablesAsync(instance, read, cancellationToken));
    }

    /// <summary>
    /// Updates the model of the report and saves all the changes in one transaction. If the update returns an error,
    /// nothing is saved. This can take as long as a data refresh, so let the user cancel it.
    /// </summary>
    public Task<Result<T>> UpdateModelAsync<T>(
        string reportId,
        Func<TabularModel, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return RunAsync(
            reportId,
            instance => _engineClient.UpdateModelAsync(instance, update, cancellationToken));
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

    private async Task<Result<T>> RunAsync<T>(string reportId, Func<DesktopInstance, Task<Result<T>>> operation)
        where T : notnull
    {
        var instance = FindInstance(reportId);
        if (instance is null)
        {
            return DesktopReportErrors.ReportClosed;
        }

        var result = await operation(instance);

        // When the user closes the report in the meantime, the engine's error only says that the connection was lost.
        if (!result.IsSuccess && FindInstance(reportId) is null)
        {
            return DesktopReportErrors.ReportClosed;
        }

        return result;
    }
}
