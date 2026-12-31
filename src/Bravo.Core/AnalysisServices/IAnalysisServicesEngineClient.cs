using System;
using System.Threading;
using System.Threading.Tasks;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.AnalysisServices;

/// <summary>
/// Reads and updates the models on Analysis Services servers. Only an administrator of the database can use the methods
/// that need the definition of the model. For anyone else, they return
/// <see cref="AnalysisServicesErrors.AdministratorRequired"/>.
/// </summary>
internal interface IAnalysisServicesEngineClient
{
    /// <summary>
    /// Returns the definition of a model or, if the user can only query it, its tables. It never reads the data.
    /// </summary>
    Task<Result<AnalysisServicesModelContent>> GetContentAsync(
        AnalysisServicesModel model,
        CancellationToken cancellationToken);

    /// <summary>
    /// Extracts what a VPAX file holds, including the statistics that come from querying the data. This can take
    /// minutes, so let the user cancel it, which also stops the query in the engine.
    /// </summary>
    Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
        AnalysisServicesModel model,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reads the data of a model. The user only needs permission to query it. Canceling also stops the query in the
    /// engine. The returned task completes only after <paramref name="read"/> has ended.
    /// </summary>
    Task<Result<T>> ReadTablesAsync<T>(
        AnalysisServicesModel model,
        Func<TableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull;

    /// <summary>
    /// Updates a model and saves all the changes in one transaction. If the update returns an error, nothing is saved.
    /// Canceling waits for the engine to answer, and throws only if nothing was saved.
    /// </summary>
    Task<Result<T>> UpdateModelAsync<T>(
        AnalysisServicesModel model,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull;
}
