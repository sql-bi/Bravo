using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Dax.Model.Extractor;
using Dax.Model.Extractor.Data;
using Microsoft.AnalysisServices;
using Database = Microsoft.AnalysisServices.Tabular.Database;
using Server = Microsoft.AnalysisServices.Tabular.Server;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

/// <summary>
/// Reads from the engines with the client library of Analysis Services, which can connect to them only on Windows.
/// </summary>
internal sealed class DesktopEngineClient : IDesktopEngineClient
{
    private static readonly TimeSpan s_queryTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The longest time that the extraction of a model can take. A model with tables of millions of rows takes about a
    /// second.
    /// </summary>
    public TimeSpan ExtractionTimeout { get; init; } = TimeSpan.FromMinutes(2);

    public Task<Result<Dax.Metadata.Model>> GetDaxModelAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken)
    {
        return RunAsync(instance, server => ExtractDaxModel(server, instance), ExtractionTimeout, cancellationToken);
    }

    public async Task<bool> HasModelAsync(DesktopInstance instance, CancellationToken cancellationToken)
    {
        var database = await RunAsync(
            instance,
            server => GetDatabase(server, instance),
            s_queryTimeout,
            cancellationToken);

        return database.IsSuccess;
    }

    private static Result<Dax.Metadata.Model> ExtractDaxModel(Server server, DesktopInstance instance)
    {
        var result = GetDatabase(server, instance);
        if (!result.IsSuccess)
        {
            return result.Error;
        }

        // The first call reads the structure of the model, the second one adds the sizes and the cardinalities. The name
        // and the version of the application only matter in a VPAX file.
        var database = result.Value;
        var daxModel = TomExtractor.GetDaxModel(database.Model, extractorApp: null, extractorVersion: null);
        using var connection = new TomConnection(server, database.Name);
        DmvExtractor.PopulateFromDmv(
            daxModel,
            connection,
            instance.Server,
            database.Name,
            extractorApp: null,
            extractorVersion: null);

        return daxModel;
    }

    /// <summary>
    /// Returns the database that holds the model of the open report.
    /// </summary>
    private static Result<Database> GetDatabase(Server server, DesktopInstance instance)
    {
        var databases = server.Databases;

        return databases.Count == 1 ? databases[0] : instance.GetMissingModelError(databases.Count);
    }

    /// <summary>
    /// Connects to the engine of an instance and runs an operation, with a single time limit for both.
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
        Func<Server, Result<T>> operation,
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

                return operation(server);
            }
        }
    }
}
