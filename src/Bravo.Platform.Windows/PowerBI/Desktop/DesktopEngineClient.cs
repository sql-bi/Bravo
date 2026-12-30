using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.AnalysisServices;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Vpax;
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
internal sealed class DesktopEngineClient(ApplicationSession session) : IDesktopEngineClient
{
    private static readonly TimeSpan s_queryTimeout = TimeSpan.FromSeconds(2);

    private readonly ApplicationSession _session = session;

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
            database => VpaxContentExtractor.Extract(database),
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

    public Task<Result<T>> ReadTablesAsync<T>(
        DesktopInstance instance,
        Func<IDesktopTableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return RunToEndAsync(
            instance,
            database =>
            {
                // Closing the connection stops the query, and prevents the next one.
                using var registration = cancellationToken.Register(database.Server.TryDisconnect);

                return read(new DesktopTableReader(database));
            },
            cancellationToken);
    }

    public Task<Result<T>> UpdateModelAsync<T>(
        DesktopInstance instance,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return RunToEndAsync(
            instance,
            database => database.Update(update, DesktopReportErrors.UpdateFailed, cancellationToken),
            cancellationToken);
    }

    private Result<Database> Connect(Server server, DesktopInstance instance, CancellationToken cancellationToken)
    {
        server.Connect(instance.CreateConnectionString(_session.ApplicationName));
        if (cancellationToken.IsCancellationRequested)
        {
            // Nobody waits for this connection any more. Closing it before it was open did nothing.
            server.TryDisconnect();
            cancellationToken.ThrowIfCancellationRequested();
        }

        var databases = server.Databases;

        return databases.Count == 1 ? databases[0] : instance.GetMissingModelError(databases.Count);
    }

    private static VpaxTools.VpaxContent ExtractVpaxContentWithStatistics(Database database)
    {
        var content = VpaxContentExtractor.Extract(database);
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

    private Result<ModelChanges> PreviewModel(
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

        var connectionString = instance.CreateConnectionString(_session.ApplicationName, database.Name);
        using var connection = new AdomdConnection(connectionString);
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
    private void CancelSession(DesktopInstance instance, string sessionId)
    {
        try
        {
            using var server = new Server();
            server.Connect(instance.CreateConnectionString(_session.ApplicationName));
            server.CancelSession(sessionId);
        }
        catch (Exception)
        {
            // The caller is gone, so there's nobody to tell. The query just goes on.
        }
    }

    /// <summary>
    /// Returns the error that matches an exception of the library, which doesn't document all the ones that it throws.
    /// </summary>
    private static Error CreateError(Exception exception)
    {
        return exception switch
        {
            TimeoutException => DesktopReportErrors.NotResponding(exception),
            ConnectionException => DesktopReportErrors.ConnectionFailed(exception),
            _ => DesktopReportErrors.ReadFailed(exception),
        };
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
    private async Task<Result<T>> RunAsync<T>(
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
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return CreateError(exception);
        }
        finally
        {
            // End a call that is still running. If the connection is already closed, this does nothing.
            server.TryDisconnect();
        }

        Result<T> Run()
        {
            using (server)
            {
                var database = Connect(server, instance, cancellationToken);

                return database.IsSuccess ? operation(database.Value) : database.Error;
            }
        }
    }

    /// <summary>
    /// Connects to an engine without a time limit and runs an operation on the database of its report. Once the
    /// operation has started, this waits for it to end even if the call is canceled, so the operation has to react to
    /// the cancellation by itself.
    /// </summary>
    private async Task<Result<T>> RunToEndAsync<T>(
        DesktopInstance instance,
        Func<Database, Result<T>> operation,
        CancellationToken cancellationToken)
        where T : notnull
    {
        var server = new Server();

        try
        {
            var database = await Task.Run(() => Connect(server, instance, cancellationToken), cancellationToken)
                .WaitAsync(cancellationToken);

            return database.IsSuccess
                ? await Task.Run(() => Run(database.Value), CancellationToken.None)
                : database.Error;
        }
        catch (Exception exception)
        {
            // A canceled operation can throw any exception.
            cancellationToken.ThrowIfCancellationRequested();

            return CreateError(exception);
        }
        finally
        {
            // End an attempt to connect that is still running. If the connection is already closed, this does nothing.
            server.TryDisconnect();
        }

        Result<T> Run(Database database)
        {
            using (server)
            {
                return operation(database);
            }
        }
    }
}
