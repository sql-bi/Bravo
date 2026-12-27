using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;
using Dax.Model.Extractor;
using Dax.Model.Extractor.Data;
using Dax.Vpax.Tools;
using Microsoft.AnalysisServices;
using Database = Microsoft.AnalysisServices.Tabular.Database;
using Server = Microsoft.AnalysisServices.Tabular.Server;

namespace Bravo.Platform.Windows.PowerBI.Desktop;

/// <summary>
/// Reads from the engines with the client library of Analysis Services, which can connect to them only on Windows.
/// </summary>
internal sealed class DesktopEngineClient : IDesktopEngineClient
{
    // A VPAX file records the application that extracted its model.
    private const string ExtractorName = "Bravo";
    private const string ExtractorVersion = ThisAssembly.NuGetPackageVersion;

    private static readonly TimeSpan s_queryTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets the time limit for the extraction of a model. A model with tables of millions of rows takes about a second.
    /// </summary>
    public TimeSpan ExtractionTimeout { get; init; } = TimeSpan.FromMinutes(2);

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken)
    {
        return RunAsync(instance, ExtractVpaxContent, ExtractionTimeout, cancellationToken);
    }

    public Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken)
    {
        // Bravo 1.x once had a time limit here, and large models exceeded it:
        // https://github.com/sql-bi/Bravo/issues/517
        return RunAsync(instance, ExtractVpaxContentWithStatistics, Timeout.InfiniteTimeSpan, cancellationToken);
    }

    public async Task<bool> HasModelAsync(DesktopInstance instance, CancellationToken cancellationToken)
    {
        var database = await RunAsync(instance, database => database, s_queryTimeout, cancellationToken);

        return database.IsSuccess;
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
        Func<Database, T> operation,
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
                var databases = server.Databases;

                return databases.Count == 1
                    ? operation(databases[0])
                    : instance.GetMissingModelError(databases.Count);
            }
        }
    }
}
