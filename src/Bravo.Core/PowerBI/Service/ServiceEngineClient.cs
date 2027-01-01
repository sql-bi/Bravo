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

    public async Task<Result<TableItem[]>> GetTablesAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        var token = await operation.GetTokenAsync(cancellationToken);
        if (!token.IsSuccess)
        {
            return token.Error;
        }

        return await RunAsync<AdomdConnection, TableItem[]>(
            () => OpenLiveConnection(model, operation, token.Value, cancellationToken),
            connection => new AdomdTableListReader(connection).Read(cancellationToken),
            connection => connection.Stop(),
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
            server => server.Stop(),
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
            server => server.Stop(),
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
                server => server.Stop(),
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
            // Update handles the cancellation itself, because the connection must stay open while it saves.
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
            // If the call was canceled in the meantime, nobody is waiting for this connection.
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

                return read(AdomdTableReader.Create(connection, BatchSize, cancellationToken));
            },
            connection => connection.Stop(),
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
            // If the call was canceled in the meantime, nobody is waiting for this connection.
            cancellationToken.ThrowIfCancellationRequested();

            return connection;
        }
        catch
        {
            connection.Dispose();

            throw;
        }
    }

    private static Task<Result<T>> RunAsync<TConnection, T>(
        Func<Result<TConnection>> connect,
        Func<TConnection, Result<T>> function,
        Action<TConnection> stop,
        ServiceOperation operation,
        CancellationToken cancellationToken)
        where TConnection : IDisposable
        where T : notnull
    {
        return EngineConnection.RunAsync(
            connect,
            function,
            stop,
            exception => operation.TokenError ?? ServiceErrors.FromEngineException(exception),
            cancellationToken);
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
