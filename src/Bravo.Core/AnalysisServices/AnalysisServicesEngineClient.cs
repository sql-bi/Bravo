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

namespace Bravo.Core.AnalysisServices;

/// <summary>
/// Connects to the servers with the Analysis Services client libraries. They sign in to a server in the network as the
/// Windows user. For a server in Azure, they first try the account of Windows, then ask the user for one and remember
/// it until Bravo closes.
/// </summary>
/// <remarks>
/// The libraries can connect over TCP only on Windows. Bravo doesn't limit the time of a request, but over HTTPS, which
/// Azure requires, the libraries stop it after 20 minutes.
/// </remarks>
internal sealed class AnalysisServicesEngineClient : IAnalysisServicesEngineClient
{
    // Each batch costs a round trip to the server.
    private const int BatchSize = 100_000;

    // The first level whose models the library can read. SQL Server 2016 introduced it.
    private const int MinimumCompatibilityLevel = 1200;

    // These properties apply only to servers in Azure. The libraries ignore them for any other server:
    // https://learn.microsoft.com/analysis-services/instances/connection-string-properties-analysis-services#authentication-and-security-properties
    private const string ChosenAccount = ";Identity Mode=Connection";
    private const string AskForAccount = $"{ChosenAccount};Interactive Login=Always";

    // What to add to each connection string whose server may have refused the account. Otherwise, the libraries would
    // keep using that account, and the user would have to restart Bravo to choose another one.
    private readonly ConcurrentDictionary<string, string> _accountProperties = new();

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
            ? await RunOnQueryConnectionAsync<AnalysisServicesModelContent>(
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
            ? await RunOnQueryConnectionAsync(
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
            // Update reacts to the cancellation by itself, because it must not close the connection while it saves.
            stop: _ => { },
            cancellationToken);
    }

    private Result<Server> Connect(AnalysisServicesModel model, CancellationToken cancellationToken)
    {
        var server = new Server();
        try
        {
            server.Connect(GetConnectionString(model));
            _accountProperties.TryUpdate(model.ConnectionString, ChosenAccount, comparisonValue: AskForAccount);
            // Nobody waits for a connection that opens after a cancellation.
            cancellationToken.ThrowIfCancellationRequested();

            return server;
        }
        catch (Exception exception)
        {
            server.Dispose();
            // The engine gives the same error for an account without access and for a missing database.
            if (exception is OperationException
                or ConnectionException { ExceptionCause: ConnectionExceptionCause.AuthenticationFailed })
            {
                _accountProperties[model.ConnectionString] = AskForAccount;
            }

            switch (exception)
            {
                // The library can't read the address.
                case ArgumentException or NotSupportedException:
                    return AnalysisServicesErrors.ConnectionFailed(exception);

                // The engine refused to open a session on the database.
                case OperationException:
                    return AnalysisServicesErrors.DatabaseNotFound(exception);

                default:
                    throw;
            }
        }
    }

    /// <summary>
    /// Opens a connection for a user who isn't an administrator of the database.
    /// </summary>
    private AdomdConnection OpenQueryConnection(AnalysisServicesModel model, CancellationToken cancellationToken)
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
        return model.ConnectionString + _accountProperties.GetValueOrDefault(model.ConnectionString);
    }

    /// <summary>
    /// Returns the database that the connection string names.
    /// </summary>
    private static Result<Database> GetDatabase(Server server)
    {
        if (server.ServerMode == ServerMode.Multidimensional)
        {
            return AnalysisServicesErrors.UnsupportedModel;
        }

        // Without a name, a connection that only queries would silently use another database.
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
            AnalysisServicesErrors.EngineFailed,
            cancellationToken);
    }

    private Task<Result<T>> RunOnQueryConnectionAsync<T>(
        AnalysisServicesModel model,
        Func<AdomdConnection, Result<T>> function,
        CancellationToken cancellationToken)
        where T : notnull
    {
        return EngineConnection.RunAsync<AdomdConnection, T>(
            () => OpenQueryConnection(model, cancellationToken),
            function,
            connection => connection.Stop(),
            AnalysisServicesErrors.EngineFailed,
            cancellationToken);
    }
}
