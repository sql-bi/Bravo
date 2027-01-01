using System;
using System.Threading;
using System.Threading.Tasks;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.AnalysisServices.Servers;

/// <summary>
/// Reads and updates the models on Analysis Services servers. Only an administrator of the database can use the methods
/// that need the definition of the model. For anyone else, they return
/// <see cref="AnalysisServicesErrors.AdministratorRequired"/>. Canceling a call also stops its query in the engine.
/// </summary>
internal interface IAnalysisServicesEngineClient
{
    /// <summary>
    /// Returns the definition of a model or, if the user can only query it, its tables. It never reads the data.
    /// </summary>
    Task<Result<AnalysisServicesModelContent>> GetContentAsync(
        AnalysisServicesModel model,
        CancellationToken cancellationToken);

    /// <inheritdoc cref="IModelProvider.GetVpaxContentAsync"/>
    Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
        AnalysisServicesModel model,
        CancellationToken cancellationToken);

    /// <inheritdoc cref="IModelProvider.ReadTablesAsync{T}"/>
    /// <remarks>
    /// The user only needs permission to query the model.
    /// </remarks>
    Task<Result<T>> ReadTablesAsync<T>(
        AnalysisServicesModel model,
        Func<TableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull;

    /// <inheritdoc cref="IModelProvider.UpdateModelAsync{T}"/>
    Task<Result<T>> UpdateModelAsync<T>(
        AnalysisServicesModel model,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull;
}
