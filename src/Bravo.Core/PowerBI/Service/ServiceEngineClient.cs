using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Bravo.Core.Vpax;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices;
using Microsoft.AnalysisServices.AdomdClient;
using Polly;
using Polly.Retry;
using Action = System.Action;
using Database = Microsoft.AnalysisServices.Tabular.Database;
using Model = Microsoft.AnalysisServices.Tabular.Model;
using Server = Microsoft.AnalysisServices.Tabular.Server;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Connects to the engines with the Analysis Services client libraries, which limit each connection attempt to one
/// minute and each request to 20 minutes.
/// </summary>
internal sealed class ServiceEngineClient(ApplicationSession session) : IServiceEngineClient
{
    // Each batch costs a round trip to the service. A table takes about a third less time with batches of 100,000 rows
    // than with batches of 10,000.
    private const int BatchSize = 100_000;

    // The engine returns this error when several semantic models in the workspace have the same name.
    private const int DuplicateNameErrorCode = unchecked((int)0xC101002B);

    // The service answers in less than half a second. Without a connection, the library would wait for a minute.
    private static readonly TimeSpan s_cancellationTimeout = TimeSpan.FromSeconds(3);

    private static readonly ResiliencePipeline s_retryPipeline = new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            BackoffType = DelayBackoffType.Exponential,
            Delay = TimeSpan.FromSeconds(2),
            MaxRetryAttempts = 2,
            ShouldHandle = new PredicateBuilder()
                .Handle<AdomdConnectionException>(exception => IsTransient(exception, exception.ExceptionCause))
                .Handle<ConnectionException>(exception => IsTransient(exception, exception.ExceptionCause)),
        })
        .Build();

    private readonly ApplicationSession _session = session;

    public async Task<Result<ServiceTable[]>> GetTablesAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        var token = await operation.GetTokenAsync(cancellationToken);
        if (!token.IsSuccess)
        {
            return token.Error;
        }

        return await RunAsync<AdomdConnection, ServiceTable[]>(
            () => OpenLiveConnection(model, operation, token.Value, cancellationToken),
            connection => new ServiceTableListReader(connection).Read(cancellationToken),
            Stop,
            operation,
            cancellationToken);
    }

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        return RunOnDatabaseAsync<VpaxTools.VpaxContent>(
            model,
            database => VpaxContentExtractor.Extract(database),
            Stop,
            operation,
            cancellationToken);
    }

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        return RunOnDatabaseAsync<VpaxTools.VpaxContent>(
            model,
            database => VpaxContentExtractor.ExtractWithStatistics(database),
            Stop,
            operation,
            cancellationToken);
    }

    public Task<Result<T>> ReadTablesAsync<T>(
        ServiceSemanticModelDetails model,
        Func<TableReader, Result<T>> read,
        ServiceOperation operation,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return model.MetadataAccess == ServiceMetadataAccess.Granted
            ? RunOnDatabaseAsync(
                model,
                database => read(new TabularTableReader(database, BatchSize)),
                Stop,
                operation,
                cancellationToken)
            : ReadTablesOverLiveConnectionAsync(model, read, operation, cancellationToken);
    }

    public Task<Result<T>> UpdateModelAsync<T>(
        ServiceSemanticModelDetails model,
        Func<Model, Result<T>> update,
        ServiceOperation operation,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return RunOnDatabaseAsync(
            model,
            database => database.Update(update, ServiceErrors.UpdateFailed, cancellationToken),
            // Update reacts to the cancellation by itself, because it must not close the connection while it saves.
            stop: _ => { },
            operation,
            cancellationToken);
    }

    /// <summary>
    /// Connects to the XMLA endpoint of the workspace, if it gives access to the definition of a semantic model.
    /// </summary>
    private Result<Server> ConnectToServer(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        ServiceToken token,
        CancellationToken cancellationToken)
    {
        var server = new Server
        {
            AccessToken = token.ToAccessToken(),
            OnAccessTokenExpired = _ => operation.GetAccessToken(),
        };
        var hasModel = false;

        try
        {
            // Don't specify the database: names aren't unique, and with a name the library can silently switch to a
            // connection that doesn't use the endpoint.
            var connectionString = model.CreateWorkspaceConnectionString(_session.ApplicationName);
            s_retryPipeline.Execute(_ => server.Connect(connectionString), cancellationToken);
            // The endpoint lists only the semantic models whose definition the user can read.
            var databases = server.Databases;
            // Nobody waits for a connection that opens after a cancellation.
            cancellationToken.ThrowIfCancellationRequested();
            hasModel = databases.Contains(model.Id);

            return hasModel ? server : ServiceErrors.XmlaRefused();
        }
        catch (ConnectionException exception)
            when (exception.ExceptionCause == ConnectionExceptionCause.XmlaEndpointDisabled)
        {
            return ServiceErrors.XmlaDisabled(exception);
        }
        // The library throws this for any error that the engine returns and doesn't say which ones mean that the user
        // has no access. That's why the page also shows the engine's message.
        catch (OperationException exception)
        {
            return ServiceErrors.XmlaRefused(exception);
        }
        finally
        {
            if (!hasModel)
            {
                server.Dispose();
            }
        }
    }

    /// <summary>
    /// Opens a live connection. If other semantic models in the workspace have the same name, the engine refuses it, so
    /// this opens a connection to the workspace instead.
    /// </summary>
    private AdomdConnection OpenLiveConnection(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        ServiceToken token,
        CancellationToken cancellationToken)
    {
        try
        {
            var connectionString = model.CreateLiveConnectionString(_session.ApplicationName, token);

            return Open(new AdomdConnection(connectionString), cancellationToken);
        }
        catch (AdomdErrorResponseException exception) when (exception.ErrorCode == DuplicateNameErrorCode)
        {
            // A connection to the workspace accepts the unique name even if the workspace has no XMLA endpoint.
            var connectionString = model.CreateWorkspaceConnectionString(_session.ApplicationName, model.UniqueName);
            var connection = new AdomdConnection(connectionString)
            {
                AccessToken = token.ToAccessToken(),
                OnAccessTokenExpired = _ => operation.GetAccessToken(),
            };

            return Open(connection, cancellationToken);
        }
    }

    private async Task<Result<T>> ReadTablesOverLiveConnectionAsync<T>(
        ServiceSemanticModelDetails model,
        Func<TableReader, Result<T>> read,
        ServiceOperation operation,
        CancellationToken cancellationToken)
        where T : notnull
    {
        // Most of these connections can't renew their token, so start with one that lasts as long as possible.
        var token = await operation.RenewTokenAsync(cancellationToken);
        if (!token.IsSuccess)
        {
            return token.Error;
        }

        var canRenewToken = false;
        var result = await RunAsync<AdomdConnection, T>(
            () => OpenLiveConnection(model, operation, token.Value, cancellationToken),
            connection =>
            {
                canRenewToken = connection.OnAccessTokenExpired is not null;

                return read(ServiceTableReader.Create(connection, BatchSize, cancellationToken));
            },
            Stop,
            operation,
            cancellationToken);
        // This is a known limitation: an export that outlasts the token stops. To remove it, open another connection
        // with a new token between two batches of rows.
        var hasTokenExpired = !canRenewToken && token.Value.ExpiresOn <= DateTimeOffset.UtcNow;
        // Go by the time, because it isn't known which exception the library throws. An error about the files has
        // nothing to do with the token.
        var isEngineError = result.Error?.Exception is not (null or IOException or UnauthorizedAccessException);

        return hasTokenExpired && isEngineError ? ServiceErrors.AccessExpired(result.Error!) : result;
    }

    /// <summary>
    /// Connects to the XMLA endpoint and runs a function on the database of a semantic model.
    /// </summary>
    private async Task<Result<T>> RunOnDatabaseAsync<T>(
        ServiceSemanticModelDetails model,
        Func<Database, Result<T>> function,
        Action<Server> stop,
        ServiceOperation operation,
        CancellationToken cancellationToken)
        where T : notnull
    {
        // The library can still connect to a workspace that has no endpoint, but only to query its models.
        if (model.MetadataAccess != ServiceMetadataAccess.Granted)
        {
            return model.MetadataAccess == ServiceMetadataAccess.XmlaDisabled
                ? ServiceErrors.XmlaDisabled()
                : ServiceErrors.XmlaRefused();
        }

        var token = await operation.GetTokenAsync(cancellationToken);
        if (!token.IsSuccess)
        {
            return token.Error;
        }

        return await RunAsync(
            () => ConnectToServer(model, operation, token.Value, cancellationToken),
            server => function(server.Databases[model.Id]),
            stop,
            operation,
            cancellationToken);
    }

    /// <summary>
    /// Opens a connection and returns it. If it can't be opened, disposes it.
    /// </summary>
    private static AdomdConnection Open(AdomdConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            s_retryPipeline.Execute(_ => connection.Open(), cancellationToken);
            // Nobody waits for a connection that opens after a cancellation.
            cancellationToken.ThrowIfCancellationRequested();

            return connection;
        }
        catch
        {
            connection.Dispose();

            throw;
        }
    }

    /// <summary>
    /// Opens a connection, runs a function that uses it, and translates the exceptions of the client libraries. If the
    /// call is canceled, this doesn't wait for the connection to open. It always waits for the function to end, because
    /// the caller may have files to clean up, so <paramref name="stop"/> has to end it.
    /// </summary>
    private static async Task<Result<T>> RunAsync<TConnection, T>(
        Func<Result<TConnection>> connect,
        Func<TConnection, Result<T>> function,
        Action<TConnection> stop,
        ServiceOperation operation,
        CancellationToken cancellationToken)
        where TConnection : IDisposable
        where T : notnull
    {
        try
        {
            // The libraries have no asynchronous methods, so WaitAsync stops the wait but not the call.
            var connection = await Task.Run(connect, cancellationToken).WaitAsync(cancellationToken);
            if (!connection.IsSuccess)
            {
                return connection.Error;
            }

            return await Task.Run(() => RunFunction(connection.Value), CancellationToken.None);
        }
        catch (Exception exception)
        {
            // A canceled function can throw any exception. The libraries also cancel their own requests when they take
            // too long, so check who canceled.
            cancellationToken.ThrowIfCancellationRequested();

            return operation.TokenError ?? ServiceErrors.EngineFailed(exception);
        }

        Result<T> RunFunction(TConnection connection)
        {
            using (connection)
            // Disposing the registration waits for the callback, so the connection stays valid until it ends.
            using (cancellationToken.Register(() => stop(connection)))
            {
                return function(connection);
            }
        }
    }

    /// <summary>
    /// Cancels the query that a connection is running, if any, and closes the connection to prevent the next one.
    /// Closing it isn't enough, because the engine would go on with the query.
    /// </summary>
    private static void Stop(AdomdConnection connection)
    {
        using var command = connection.CreateCommand();
        Task.Run(() => TryRun(command.Cancel)).Wait(s_cancellationTimeout);
        TryRun(() => connection.Close(endSession: false));

        static void TryRun(Action action)
        {
            try
            {
                action();
            }
            catch (Exception)
            {
                // Closing a connection that is waiting for a response throws an exception, but closes it.
            }
        }
    }

    /// <inheritdoc cref="Stop(AdomdConnection)"/>
    private static void Stop(Server server)
    {
        Task.Run(server.TryCancelCommand).Wait(s_cancellationTimeout);
        server.TryDisconnect();
    }

    /// <summary>
    /// Determines whether another attempt may succeed. The library doesn't report the cause of a lost connection, so
    /// this also checks the original exception.
    /// </summary>
    private static bool IsTransient(Exception exception, ConnectionExceptionCause cause)
    {
        return cause is ConnectionExceptionCause.Timeout or ConnectionExceptionCause.TransportInfrastructureError
            || exception.GetBaseException() is IOException or SocketException;
    }
}
