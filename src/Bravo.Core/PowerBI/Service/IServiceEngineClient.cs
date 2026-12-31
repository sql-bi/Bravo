using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Reads and updates the semantic models in the Analysis Services engines of the Power BI service. If the XMLA endpoint
/// doesn't give access to the definition of a model, the methods that need it return
/// <see cref="ServiceErrors.XmlaDisabled"/> or <see cref="ServiceErrors.XmlaRefused"/>.
/// </summary>
internal interface IServiceEngineClient
{
    /// <summary>
    /// Returns the tables of a semantic model. The user only needs permission to query it.
    /// </summary>
    Task<Result<QueryableTable[]>> GetTablesAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken);

    /// <summary>
    /// Extracts the VertiPaq Analyzer model of a semantic model and its Tabular database, without reading any data.
    /// </summary>
    Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken);

    /// <summary>
    /// Extracts the same content as <see cref="GetVpaxContentAsync"/>, including the statistics that come from querying
    /// the data. This can take minutes, so let the user cancel it, which also stops the query in the engine.
    /// </summary>
    Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reads the data of a semantic model. If <see cref="ServiceSemanticModelDetails.MetadataAccess"/> says that the
    /// user can't read its definition, this uses a connection that can only query it. Canceling also stops the query in
    /// the engine. The returned task completes only after <paramref name="read"/> has ended.
    /// </summary>
    Task<Result<T>> ReadTablesAsync<T>(
        ServiceSemanticModelDetails model,
        Func<TableReader, Result<T>> read,
        ServiceOperation operation,
        CancellationToken cancellationToken)
        where T : notnull;

    /// <summary>
    /// Updates a semantic model and saves all the changes in one transaction. If the update returns an error, nothing
    /// is saved. Canceling waits for the engine to answer, and throws only if nothing was saved.
    /// </summary>
    Task<Result<T>> UpdateModelAsync<T>(
        ServiceSemanticModelDetails model,
        Func<Model, Result<T>> update,
        ServiceOperation operation,
        CancellationToken cancellationToken)
        where T : notnull;
}
