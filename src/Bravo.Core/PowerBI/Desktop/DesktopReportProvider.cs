using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Dax.Template.Model;
using Dax.Vpax.Tools;
using Model = Bravo.Core.DataModel.Model;
using ServerMode = Microsoft.AnalysisServices.ServerMode;
using TabularModel = Microsoft.AnalysisServices.Tabular.Model;

namespace Bravo.Core.PowerBI.Desktop;

internal sealed class DesktopReportProvider(
    IDesktopEngineClient engineClient,
    IDesktopInstanceDiscovery instanceDiscovery)
    : IModelProvider
{
    private readonly IDesktopEngineClient _engineClient = engineClient;
    private readonly IDesktopInstanceDiscovery _instanceDiscovery = instanceDiscovery;

    /// <summary>
    /// Finds the report whose engine listens on the given address. Returns <see langword="null"/> if there's none. It
    /// doesn't ask the engine for the state of the report, which could take a while.
    /// </summary>
    public DesktopReport? FindReport(string server)
    {
        var instance = _instanceDiscovery.GetInstances().SingleOrDefault(instance => instance.IsEngineAddress(server));

        return instance?.ToReport();
    }

    /// <summary>
    /// Returns the name of the report's file without its extension, or an empty string if Power BI Desktop doesn't show
    /// the name.
    /// </summary>
    public Task<Result<string>> GetFileNameAsync(string reportId, CancellationToken cancellationToken)
    {
        var instance = FindInstance(reportId);
        Result<string> fileName = instance is null
            ? DesktopReportErrors.ReportClosed
            : instance.Title.NameWithoutMarker;

        return Task.FromResult(fileName);
    }

    public async Task<Result<Model>> GetModelAsync(string reportId, CancellationToken cancellationToken)
    {
        var content = await RunAsync(
            reportId,
            instance => _engineClient.GetVpaxContentAsync(instance, cancellationToken));

        if (!content.IsSuccess)
        {
            return content.Error;
        }

        var database = content.Value.TomDatabase;

        return new Model(content.Value.DaxModel, database)
        {
            // The engine of the regular Power BI Desktop runs in SharePoint mode.
            IsForReportServer = database.Server is { ServerMode: not ServerMode.SharePoint },
        };
    }

    public async Task<IReadOnlyList<DesktopReport>> GetReportsAsync(CancellationToken cancellationToken)
    {
        var instances = _instanceDiscovery.GetInstances();

        // Ask all of them at once, so that a slow instance doesn't hold up the others.
        return await Task.WhenAll(instances.Select(instance => GetReportAsync(instance, cancellationToken)));
    }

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

    public Task<Result<T>> ReadTablesAsync<T>(
        string reportId,
        Func<TableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return RunAsync(
            reportId,
            instance => _engineClient.ReadTablesAsync(instance, read, cancellationToken));
    }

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
        var check = await _engineClient.CheckModelAsync(instance, cancellationToken);
        // The title alone can't tell a report that is loading from one that was never saved.
        var isLoading = instance.Title.MayBeLoading && !check.IsSuccess;

        return instance.ToReport() with
        {
            IsLoading = isLoading,
            HasLiveConnection = check.Error == DesktopReportErrors.LiveConnection,
        };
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
