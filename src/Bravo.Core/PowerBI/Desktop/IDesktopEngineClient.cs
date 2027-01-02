using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Dax.Template.Model;
using Dax.Vpax.Tools;
using Model = Microsoft.AnalysisServices.Tabular.Model;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Reads and updates the models in the Analysis Services engines of Power BI Desktop.
/// </summary>
internal interface IDesktopEngineClient
{
    /// <summary>
    /// Checks whether the engine has a model. If it doesn't, or if it doesn't answer in time, the error gives the reason.
    /// </summary>
    Task<Result> CheckModelAsync(DesktopInstance instance, CancellationToken cancellationToken);

    /// <summary>
    /// Extracts the VertiPaq Analyzer model of the open report and its Tabular database, which are what a VPAX file
    /// holds. The model lacks the statistics that come from querying the data.
    /// </summary>
    Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken);

    /// <summary>
    /// Extracts the same content as <see cref="GetVpaxContentAsync"/>, including the statistics. This can take minutes
    /// and has no time limit, so let the user cancel it.
    /// </summary>
    Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken);

    /// <summary>
    /// Lets the caller change a copy of the open report's model, and adds sample rows to the calculated tables that
    /// have changed. If the number of rows is zero or less, adds none. Nothing is saved, so the report stays as it is.
    /// </summary>
    /// <remarks>
    /// The engine calculates the tables to return their rows, which can take a long time. There's no time limit, so let
    /// the user cancel, which also stops the engine.
    /// </remarks>
    Task<Result<ModelChanges>> PreviewModelAsync(
        DesktopInstance instance,
        Func<Model, Result<ModelChanges>> change,
        int rowCount,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reads something from the model of the open report. Returns an error if the engine doesn't answer in time.
    /// </summary>
    Task<Result<T>> ReadModelAsync<T>(
        DesktopInstance instance,
        Func<Model, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull;

    /// <summary>
    /// Reads the data of the open report over a single connection. Large tables can take minutes and there's no time
    /// limit, so let the user cancel. Even then, the returned task completes only after <paramref name="read"/> has
    /// ended, so the caller can rely on its cleanup.
    /// </summary>
    Task<Result<T>> ReadTablesAsync<T>(
        DesktopInstance instance,
        Func<TableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull;

    /// <summary>
    /// Updates the model of the open report and saves all the changes in one transaction. If the update returns an
    /// error, nothing is saved.
    /// </summary>
    /// <remarks>
    /// This can take a long time. The engine first waits for a data refresh or a slow query to finish, and in a model
    /// with thousands of measures it needs many seconds to save even one change. There's no time limit, so let the
    /// user cancel. Canceling waits for the engine to answer, and throws only if nothing was saved.
    /// </remarks>
    Task<Result<T>> UpdateModelAsync<T>(
        DesktopInstance instance,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull;
}
