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
using Server = Microsoft.AnalysisServices.Tabular.Server;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Connects to the engines with the Analysis Services client libraries, which limit each connection attempt to one
/// minute and each request to 20 minutes.
/// </summary>
internal sealed class ServiceEngineClient(ApplicationSession session) : IServiceEngineClient
{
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

    public Task<Result<ServiceTable[]>> GetTablesAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        return RunAsync(operation, ReadTables, cancellationToken);

        Result<ServiceTable[]> ReadTables(ServiceToken token)
        {
            using var connection = s_retryPipeline.Execute(
                _ => OpenLiveConnection(model, operation, token, cancellationToken),
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            return new ServiceTableListReader(connection).Read(cancellationToken);
        }
    }

    public async Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken)
    {
        // ExtractContent disposes the server, because disposing it here could wait for the engine.
        var server = new Server();
        try
        {
            return await RunAsync(operation, ExtractContent, cancellationToken);
        }
        finally
        {
            // Close the connection to end a call that is still running. If it's already closed, this does nothing.
            server.Disconnect(endSession: false);
        }

        Result<VpaxTools.VpaxContent> ExtractContent(ServiceToken token)
        {
            using (server)
            {
                server.AccessToken = token.ToAccessToken();
                server.OnAccessTokenExpired = _ => operation.RenewAccessToken(cancellationToken);
                var database = ConnectToDatabase(server, model, cancellationToken);

                return database.IsSuccess ? VpaxContentExtractor.Extract(database.Value) : database.Error;
            }
        }
    }

    /// <summary>
    /// Connects to the XMLA endpoint of the workspace and returns the database of a semantic model.
    /// </summary>
    private Result<Database> ConnectToDatabase(
        Server server,
        ServiceSemanticModelDetails model,
        CancellationToken cancellationToken)
    {
        try
        {
            // Don't specify the database: names aren't unique, and with a name the library can silently switch to a
            // connection that doesn't use the endpoint.
            var connectionString = model.CreateWorkspaceConnectionString(_session.ApplicationName);
            s_retryPipeline.Execute(_ => server.Connect(connectionString), cancellationToken);
            // Closing a connection that isn't open yet does nothing, so stop here if the call has been canceled.
            cancellationToken.ThrowIfCancellationRequested();

            // The endpoint lists only the semantic models whose definition the user can read.
            return server.Databases.Find(model.Id) is { } database ? database : ServiceErrors.XmlaRefused();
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

            return Open(new AdomdConnection(connectionString));
        }
        catch (AdomdErrorResponseException exception) when (exception.ErrorCode == DuplicateNameErrorCode)
        {
            // A connection to the workspace accepts the unique name even if the workspace has no XMLA endpoint.
            var connectionString = model.CreateWorkspaceConnectionString(_session.ApplicationName, model.UniqueName);
            var connection = new AdomdConnection(connectionString)
            {
                AccessToken = token.ToAccessToken(),
                OnAccessTokenExpired = _ => operation.RenewAccessToken(cancellationToken),
            };

            return Open(connection);
        }
    }

    /// <summary>
    /// Opens a connection and returns it. If it can't be opened, disposes it.
    /// </summary>
    private static AdomdConnection Open(AdomdConnection connection)
    {
        try
        {
            connection.Open();

            return connection;
        }
        catch
        {
            connection.Dispose();

            throw;
        }
    }

    /// <summary>
    /// Runs a function that uses the client libraries, and translates their exceptions. If the call is canceled, this
    /// stops waiting at once.
    /// </summary>
    private static async Task<Result<T>> RunAsync<T>(
        ServiceOperation operation,
        Func<ServiceToken, Result<T>> function,
        CancellationToken cancellationToken)
        where T : notnull
    {
        var token = await operation.GetTokenAsync(cancellationToken);
        if (!token.IsSuccess)
        {
            return token.Error;
        }

        try
        {
            // The libraries have no asynchronous methods, so WaitAsync stops the wait but not the call.
            return await Task.Run(() => function(token.Value), cancellationToken).WaitAsync(cancellationToken);
        }
        // The libraries also cancel their own requests when they take too long, so check who canceled.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            return operation.TokenError ?? ServiceErrors.EngineFailed(exception);
        }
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
