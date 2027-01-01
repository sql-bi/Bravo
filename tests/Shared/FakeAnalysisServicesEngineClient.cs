using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.AnalysisServices;
using Bravo.Core.AnalysisServices.Servers;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for the Analysis Services servers.
/// </summary>
internal sealed class FakeAnalysisServicesEngineClient : FakeEngineClient, IAnalysisServicesEngineClient
{
    private readonly ConcurrentQueue<AnalysisServicesModel> _models = new();

    /// <summary>
    /// The result of <see cref="GetContentAsync"/>. By default, the user is an administrator of the database.
    /// </summary>
    public Result<AnalysisServicesModelContent>? Content { get; set; }

    /// <summary>
    /// The model of each call so far.
    /// </summary>
    public IReadOnlyList<AnalysisServicesModel> Models => [.. _models];

    /// <summary>
    /// Creates what a user who can only query the model gets.
    /// </summary>
    public static AnalysisServicesModelContent CreateTablesOnlyContent()
    {
        return new AnalysisServicesModelContent(
            Model: null,
            [new TableItem("Sales", RowCount: 2, IsDateTable: false, HasColumns: true)]);
    }

    public Task<Result<AnalysisServicesModelContent>> GetContentAsync(
        AnalysisServicesModel model,
        CancellationToken cancellationToken)
    {
        _models.Enqueue(model);
        if (Content is not null)
        {
            return Task.FromResult(Content);
        }

        var vpaxContent = SampleVpaxFile.CreateContent();
        var definition = new Core.DataModel.Model(vpaxContent.DaxModel, TomDatabase);

        return Task.FromResult<Result<AnalysisServicesModelContent>>(
            new AnalysisServicesModelContent(definition, Tables: []));
    }

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
        AnalysisServicesModel model,
        CancellationToken cancellationToken)
    {
        _models.Enqueue(model);

        return Task.FromResult<Result<VpaxTools.VpaxContent>>(SampleVpaxFile.CreateContent());
    }

    public Task<Result<T>> ReadTablesAsync<T>(
        AnalysisServicesModel model,
        Func<TableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        _models.Enqueue(model);

        return ReadTablesAsync(read, cancellationToken);
    }

    public Task<Result<T>> UpdateModelAsync<T>(
        AnalysisServicesModel model,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull
    {
        _models.Enqueue(model);

        return UpdateModelAsync(update, cancellationToken);
    }
}
