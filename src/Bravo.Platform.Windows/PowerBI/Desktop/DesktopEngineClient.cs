using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Dax.Model.Extractor;
using Dax.Model.Extractor.Data;
using Dax.Template.Model;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices;
using Microsoft.AnalysisServices.AdomdClient;
using Database = Microsoft.AnalysisServices.Tabular.Database;
using Model = Microsoft.AnalysisServices.Tabular.Model;
using Server = Microsoft.AnalysisServices.Tabular.Server;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

/// <summary>
/// Connects to the engines with the client library of Analysis Services, which can do so only on Windows.
/// </summary>
internal sealed class DesktopEngineClient : IDesktopEngineClient
{
    // A VPAX file records the application that extracted its model.
    private const string ExtractorName = "Bravo";
    private const string ExtractorVersion = ThisAssembly.NuGetPackageVersion;

    private static readonly TimeSpan s_queryTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets the time limit for reading or extracting a model. One with tables of millions of rows takes about a second.
    /// </summary>
    public TimeSpan ExtractionTimeout { get; init; } = TimeSpan.FromMinutes(2);

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken)
    {
        return RunAsync<VpaxTools.VpaxContent>(
            instance,
            database => ExtractVpaxContent(database),
            ExtractionTimeout,
            cancellationToken);
    }

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken)
    {
        // Bravo 1.x once had a time limit here, and large models exceeded it:
        // https://github.com/sql-bi/Bravo/issues/517
        return RunAsync<VpaxTools.VpaxContent>(
            instance,
            database => ExtractVpaxContentWithStatistics(database),
            Timeout.InfiniteTimeSpan,
            cancellationToken);
    }

    public async Task<bool> HasModelAsync(DesktopInstance instance, CancellationToken cancellationToken)
    {
        var database = await RunAsync<Database>(instance, database => database, s_queryTimeout, cancellationToken);

        return database.IsSuccess;
    }

    public Task<Result<ModelChanges>> PreviewModelAsync(
        DesktopInstance instance,
        Func<Model, Result<ModelChanges>> change,
        int rowCount,
        CancellationToken cancellationToken)
    {
        return RunAsync(
            instance,
            database => PreviewModel(instance, database, change, rowCount, cancellationToken),
            Timeout.InfiniteTimeSpan,
            cancellationToken);
    }

    public Task<Result<T>> ReadModelAsync<T>(
        DesktopInstance instance,
        Func<Model, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return RunAsync(instance, database => read(database.Model), ExtractionTimeout, cancellationToken);
    }

    public async Task<Result<T>> ReadTablesAsync<T>(
        DesktopInstance instance,
        Func<IDesktopTableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        // Held while the caller's function runs, so that a canceled call can wait for it to end.
        var readLock = new SemaphoreSlim(initialCount: 1);

        try
        {
            return await RunAsync(instance, Read, Timeout.InfiniteTimeSpan, cancellationToken);
        }
        finally
        {
            // RunAsync doesn't wait for a canceled operation, but the caller may have files to clean up. By now the
            // connection is closed, so the operation can't read any more rows and is about to end.
            await readLock.WaitAsync(CancellationToken.None);
        }

        Result<T> Read(Database database)
        {
            // After a cancellation this throws even if the lock is free, so the function never starts once the call has
            // returned.
            readLock.Wait(cancellationToken);
            try
            {
                return read(new DesktopTableReader(database));
            }
            finally
            {
                readLock.Release();
            }
        }
    }

    public Task<Result<T>> UpdateModelAsync<T>(
        DesktopInstance instance,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return RunAsync(
            instance,
            database => UpdateModel(database.Model, update, cancellationToken),
            Timeout.InfiniteTimeSpan,
            cancellationToken);
    }

    private static VpaxTools.VpaxContent ExtractVpaxContent(Database database)
    {
        // The first call reads the structure of the model, and the second one adds the sizes and the cardinalities.
        var daxModel = TomExtractor.GetDaxModel(database.Model, ExtractorName, ExtractorVersion);
        using var connection = new TomConnection(database.Server, database.Name);
        DmvExtractor.PopulateFromDmv(
            daxModel,
            connection,
            database.Server.Name,
            database.Name,
            ExtractorName,
            ExtractorVersion);

        return new VpaxTools.VpaxContent
        {
            DaxModel = daxModel,
            TomDatabase = database,
        };
    }

    private static VpaxTools.VpaxContent ExtractVpaxContentWithStatistics(Database database)
    {
        var content = ExtractVpaxContent(database);
        using var connection = new TomConnection(database.Server, database.Name);
        // Bravo 1.x adds the statistics with this method too. Its replacement opens its own connections, so canceling
        // the extraction wouldn't stop it. The method is obsolete because of Direct Lake tables, which the engine of
        // Power BI Desktop doesn't support.
#pragma warning disable CS0618
        StatExtractor.UpdateStatisticsModel(
            content.DaxModel,
            connection,
            analyzeDirectQuery: true,
            analyzeDirectLake: Dax.Metadata.DirectLakeExtractionMode.Full);
#pragma warning restore CS0618

        return content;
    }

    private static Result<ModelChanges> PreviewModel(
        DesktopInstance instance,
        Database database,
        Func<Model, Result<ModelChanges>> change,
        int rowCount,
        CancellationToken cancellationToken)
    {
        // The changes stay in this copy of the model, because nothing saves them.
        var changes = change(database.Model);
        if (!changes.IsSuccess)
        {
            return changes;
        }

        using var connection = new AdomdConnection($"Data Source={instance.Server};Initial Catalog={database.Name}");
        try
        {
            connection.Open();
            var sessionId = connection.SessionID;
            // The library checks the token only between two queries. The work goes to another thread because the code
            // that cancels the token waits for this callback, and the engine can be slow to answer.
            using var registration = cancellationToken.Register(
                () => Task.Run(() => CancelSession(instance, sessionId)));

            changes.Value.PopulatePreview(connection, database.Model, rowCount, cancellationToken);

            return changes;
        }
        catch (AdomdException exception)
        {
            return DesktopReportErrors.PreviewFailed(exception);
        }
    }

    /// <summary>
    /// Stops the query that a session is running, and any other that it receives. Closing its connection isn't enough:
    /// if the query has only just started, the engine sometimes doesn't notice and completes it.
    /// </summary>
    private static void CancelSession(DesktopInstance instance, string sessionId)
    {
        try
        {
            using var server = new Server();
            server.Connect($"Data Source={instance.Server}");
            server.CancelSession(sessionId);
        }
        catch (Exception)
        {
            // The caller is gone, so there's nobody to tell. The query just goes on.
        }
    }

    private static Result<T> UpdateModel<T>(
        Model model,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull
    {
        var result = update(model);
        if (!result.IsSuccess)
        {
            return result;
        }

        // After a cancellation nobody waits for this code any more, but it still runs.
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            // The library doesn't check for conflicts. If another program changed the same property after this model was
            // read, or the engine was still working on that change, this overwrites it.
            model.SaveChanges();

            return result;
        }
        // The engine refused the changes, or the library did before it sent them.
        catch (Exception exception) when (exception is AmoException or InvalidOperationException)
        {
            return DesktopReportErrors.UpdateFailed(exception);
        }
    }

    /// <summary>
    /// Connects to an engine and runs an operation on the database of its report, with a single time limit for both.
    /// </summary>
    /// <remarks>
    /// The connection string has two timeouts, but over TCP neither can replace this limit:
    /// <list type="bullet">
    /// <item>Connect Timeout covers only the connection and the sign-in. After that, the library waits forever.</item>
    /// <item>Timeout is enforced by the engine, although the documentation says that the library enforces it. A slow
    /// engine stops in time, but a frozen one never does. It also applies to each request separately, and an extraction
    /// makes many of them.</item>
    /// </list>
    /// </remarks>
    private static async Task<Result<T>> RunAsync<T>(
        DesktopInstance instance,
        Func<Database, Result<T>> operation,
        TimeSpan timeout,
        CancellationToken cancellationToken)
        where T : notnull
    {
        // Run disposes the server: disposing it here could wait for the engine beyond the time limit.
        var server = new Server();

        try
        {
            // The library has no asynchronous methods, so WaitAsync stops the wait but not the call.
            return await Task.Run(Run, cancellationToken).WaitAsync(timeout, cancellationToken);
        }
        catch (TimeoutException exception)
        {
            return DesktopReportErrors.NotResponding(exception);
        }
        catch (ConnectionException exception)
        {
            return DesktopReportErrors.ConnectionFailed(exception);
        }
        // The library doesn't document the other exceptions that it throws.
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return DesktopReportErrors.ReadFailed(exception);
        }
        finally
        {
            // Close the connection to end a call that is still running. Ending the session as well would wait for the
            // engine. If the connection is already closed, this does nothing.
            server.Disconnect(endSession: false);
        }

        Result<T> Run()
        {
            using (server)
            {
                server.Connect($"Data Source={instance.Server}");
                // Closing a connection that isn't open yet does nothing, so stop here if the call has been canceled.
                cancellationToken.ThrowIfCancellationRequested();
                var databases = server.Databases;

                return databases.Count == 1
                    ? operation(databases[0])
                    : instance.GetMissingModelError(databases.Count);
            }
        }
    }
}
