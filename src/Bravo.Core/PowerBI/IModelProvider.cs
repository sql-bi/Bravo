using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.PowerBI;

/// <summary>
/// Gives the features access to the models of one source: the reports that are open in Power BI Desktop or the semantic
/// models of the Power BI service.
/// </summary>
internal interface IModelProvider
{
    /// <summary>
    /// Returns a name to suggest for the files that the user saves, without an extension. It's empty if the model has
    /// no name yet.
    /// </summary>
    Task<Result<string>> GetFileNameAsync(string modelId, CancellationToken cancellationToken);

    /// <summary>
    /// Extracts what a VPAX file holds, including the statistics that come from querying the data. This can take
    /// minutes, so let the user cancel it.
    /// </summary>
    Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(string modelId, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the data of the tables over a single connection. Large tables can take minutes, so let the user cancel it.
    /// Even then, the returned task completes only after <paramref name="read"/> has ended, so the caller can rely on
    /// its cleanup.
    /// </summary>
    Task<Result<T>> ReadTablesAsync<T>(
        string modelId,
        Func<TableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull;

    /// <summary>
    /// Updates the model and saves all the changes in one transaction. If the update returns an error, nothing is
    /// saved.
    /// </summary>
    /// <remarks>
    /// This can take as long as a data refresh or a slow query, so let the user cancel it. Canceling asks the engine to
    /// discard the changes and waits for its answer. An <see cref="OperationCanceledException"/> means that nothing was
    /// saved. If the engine had already accepted the changes, this returns the result as if nobody had canceled.
    /// </remarks>
    Task<Result<T>> UpdateModelAsync<T>(
        string modelId,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull;
}
