using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Files;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.AnalysisServices.Servers;

/// <summary>
/// Provides the models on Analysis Services servers that the user has opened since Bravo started. The page knows only
/// their IDs, so it can never see a connection string or choose a server.
/// </summary>
internal sealed class AnalysisServicesModelProvider(IAnalysisServicesEngineClient engineClient) : IModelProvider
{
    private readonly IAnalysisServicesEngineClient _engineClient = engineClient;
    private readonly ConcurrentDictionary<string, AnalysisServicesModel> _models = new();

    /// <summary>
    /// Adds a model, or replaces the one that has the same ID.
    /// </summary>
    public void Add(AnalysisServicesModel model)
    {
        _models[model.Id] = model;
    }

    /// <inheritdoc cref="IAnalysisServicesEngineClient.GetContentAsync"/>
    public Task<Result<AnalysisServicesModelContent>> GetContentAsync(string id, CancellationToken cancellationToken)
    {
        return _engineClient.GetContentAsync(_models[id], cancellationToken);
    }

    public Task<Result<string>> GetFileNameAsync(string id, CancellationToken cancellationToken)
    {
        return Task.FromResult<Result<string>>(FileName.Create(_models[id].Name));
    }

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(string id, CancellationToken cancellationToken)
    {
        return _engineClient.GetVpaxContentWithStatisticsAsync(_models[id], cancellationToken);
    }

    public Task<Result<T>> ReadTablesAsync<T>(
        string id,
        Func<TableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return _engineClient.ReadTablesAsync(_models[id], read, cancellationToken);
    }

    public Task<Result<T>> UpdateModelAsync<T>(
        string id,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return _engineClient.UpdateModelAsync(_models[id], update, cancellationToken);
    }
}
