using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Vpax;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices;
using Microsoft.AnalysisServices.AdomdClient;
using Database = Microsoft.AnalysisServices.Tabular.Database;
using Model = Microsoft.AnalysisServices.Tabular.Model;
using Server = Microsoft.AnalysisServices.Tabular.Server;

namespace Bravo.Core.AnalysisServices.Servers;

/// <summary>
/// Connects to the servers with the Analysis Services client libraries. On-premises servers authenticate the Windows
/// user. For a server in Azure, the libraries try the user's Windows account first. If they can't sign in with it, they
/// ask for an account and remember it until Bravo closes.
/// </summary>
/// <remarks>
/// The libraries can connect over TCP only on Windows. Bravo sets no time limit on requests, but over HTTPS, which
/// Azure requires, the libraries cancel them after 20 minutes.
/// </remarks>
internal sealed class AnalysisServicesEngineClient(ApplicationSession session) : IAnalysisServicesEngineClient
{
    // Each batch costs a round trip to the server.
    private const int BatchSize = 100_000;

    // The library can't read models with a lower compatibility level. SQL Server 2016 introduced this one.
    private const int MinimumCompatibilityLevel = 1200;

    // The libraries ignore these properties unless the server is in Azure:
    // https://learn.microsoft.com/analysis-services/instances/connection-string-properties-analysis-services#authentication-and-security-properties
    private const string ChosenAccountProperties = ";Identity Mode=Connection";
    private const string AccountPromptProperties = $"{ChosenAccountProperties};Interactive Login=Always";

    // The properties to add for a server that may have refused the account, by the ID of the model. Without them, the
    // libraries would keep trying the same account. If it's the Windows account, not even restarting Bravo would let
    // the user choose another one.
    private readonly ConcurrentDictionary<string, string> _accountProperties = new();
    private readonly ApplicationSession _session = session;

    public async Task<Result<AnalysisServicesModelContent>> GetContentAsync(
        AnalysisServicesModel model,
        CancellationToken cancellationToken)
    {
        var content = await RunOnDatabaseAsync<AnalysisServicesModelContent>(
            model,
            database =>
            {
                var content = VpaxContentExtractor.Extract(database);

                return new AnalysisServicesModelContent(new DataModel.Model(content.DaxModel, database), Tables: []);
            },
            server => server.Stop(),
            cancellationToken);

        return content.Error == AnalysisServicesErrors.AdministratorRequired
            ? await RunOnAdomdConnectionAsync<AnalysisServicesModelContent>(
                model,
                connection =>
                {
                    var tables = new AdomdTableListReader(connection).Read(cancellationToken);

                    return new AnalysisServicesModelContent(Model: null, tables);
                },
                cancellationToken)
            : content;
    }

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
        AnalysisServicesModel model,
        CancellationToken cancellationToken)
    {
        return RunOnDatabaseAsync<VpaxTools.VpaxContent>(
            model,
            database => VpaxContentExtractor.ExtractWithStatistics(database),
            server => server.Stop(),
            cancellationToken);
    }

    public async Task<Result<T>> ReadTablesAsync<T>(
        AnalysisServicesModel model,
        Func<TableReader, Result<T>> read,
        CancellationToken cancellationToken)
        where T : notnull
    {
        var result = await RunOnDatabaseAsync(
            model,
            database => read(new TabularTableReader(database, BatchSize)),
            server => server.Stop(),
            cancellationToken);

        return result.Error == AnalysisServicesErrors.AdministratorRequired
            ? await RunOnAdomdConnectionAsync(
                model,
                connection => read(AdomdTableReader.Create(connection, BatchSize, cancellationToken)),
                cancellationToken)
            : result;
    }

    public Task<Result<T>> UpdateModelAsync<T>(
        AnalysisServicesModel model,
        Func<Model, Result<T>> update,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return RunOnDatabaseAsync(
            model,
            database => database.Update(update, AnalysisServicesErrors.UpdateFailed, cancellationToken),
            // Update handles the cancellation itself, because the connection must stay open while it saves.
            stop: _ => { },
            cancellationToken);
    }

    private Result<Server> Connect(AnalysisServicesModel model, CancellationToken cancellationToken)
    {
        var server = new Server();
        try
        {
            server.Connect(GetConnectionString(model));
            KeepChosenAccount(model);
            // If the call was canceled in the meantime, nobody is waiting for this connection.
            cancellationToken.ThrowIfCancellationRequested();

            return server;
        }
        catch (Exception exception)
        {
            server.Dispose();
            if (MayBeAccountRefusal(exception))
            {
                PromptForAccount(model);
            }

            cancellationToken.ThrowIfCancellationRequested();

            return AnalysisServicesErrors.FromConnectException(exception);
        }
    }

    /// <summary>
    /// Opens an ADOMD.NET connection, which needs only permission to query the database.
    /// </summary>
    private AdomdConnection OpenAdomdConnection(AnalysisServicesModel model, CancellationToken cancellationToken)
    {
        var connection = new AdomdConnection(GetConnectionString(model));
        try
        {
            connection.Open();
            cancellationToken.ThrowIfCancellationRequested();

            return connection;
        }
        catch
        {
            connection.Dispose();

            throw;
        }
    }

    private string GetConnectionString(AnalysisServicesModel model)
    {
        return model.CreateConnectionString(_session.ApplicationName) + _accountProperties.GetValueOrDefault(model.Id);
    }

    private void KeepChosenAccount(AnalysisServicesModel model)
    {
        _accountProperties.TryUpdate(model.Id, ChosenAccountProperties, comparisonValue: AccountPromptProperties);
    }

    private void PromptForAccount(AnalysisServicesModel model)
    {
        _accountProperties[model.Id] = AccountPromptProperties;
    }

    private static bool MayBeAccountRefusal(Exception exception)
    {
        // The engine returns the same error when the database doesn't exist and when the account has no access to it.
        return exception is OperationException
            or ConnectionException { ExceptionCause: ConnectionExceptionCause.AuthenticationFailed };
    }

    /// <summary>
    /// Returns the database that the connection string names, or an error that says why Bravo can't read its
    /// definition.
    /// </summary>
    private static Result<Database> GetDatabase(Server server)
    {
        if (server.ServerMode == ServerMode.Multidimensional)
        {
            return AnalysisServicesErrors.UnsupportedModel;
        }

        // Without a name, an ADOMD.NET connection would silently use another database.
        if (server.ConnectionInfo.Catalog is not { Length: > 0 } name)
        {
            return AnalysisServicesErrors.DatabaseNotFound();
        }

        // The server lists only the databases that the user administers.
        if (server.Databases.FindByName(name) is not { } database)
        {
            return AnalysisServicesErrors.AdministratorRequired;
        }

        return database.CompatibilityLevel >= MinimumCompatibilityLevel
            ? database
            : AnalysisServicesErrors.UnsupportedModel;
    }

    private Task<Result<T>> RunOnDatabaseAsync<T>(
        AnalysisServicesModel model,
        Func<Database, Result<T>> function,
        Action<Server> stop,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return EngineConnection.RunAsync(
            () => Connect(model, cancellationToken),
            server =>
            {
                var database = GetDatabase(server);

                return database.IsSuccess ? function(database.Value) : database.Error;
            },
            stop,
            AnalysisServicesErrors.FromException,
            cancellationToken);
    }

    private Task<Result<T>> RunOnAdomdConnectionAsync<T>(
        AnalysisServicesModel model,
        Func<AdomdConnection, Result<T>> function,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return EngineConnection.RunAsync<AdomdConnection, T>(
            () => OpenAdomdConnection(model, cancellationToken),
            function,
            connection => connection.Stop(),
            AnalysisServicesErrors.FromException,
            cancellationToken);
    }
}
