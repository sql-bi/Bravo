using System;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Activation;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Tabular;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBIDesktop;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Platform.Windows.PowerBI.Tabular;

/// <summary>
/// Opens tabular sessions with the Analysis Services client library: every call opens a new connection.
/// </summary>
public sealed class TabularSessionFactory : ITabularSessionFactory
{
    private static readonly TimeSpan s_connectTimeout = TimeSpan.FromSeconds(15);

    private readonly ActivatedServers _activatedServers;
    private readonly Func<ImmutableArray<PowerBIDesktopInstance>> _findInstances;

    public TabularSessionFactory(ActivatedServers activatedServers)
        : this(activatedServers, PowerBIDesktopInstance.GetInstances)
    {
    }

    // For tests: they pass the instances of Power BI Desktop as data, in place of the ones that are running.
    internal TabularSessionFactory(
        ActivatedServers activatedServers,
        Func<ImmutableArray<PowerBIDesktopInstance>> findInstances)
    {
        _activatedServers = activatedServers;
        _findInstances = findInstances;
    }

    public async Task<ITabularSession> OpenAsync(TabularSessionTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();

        var (dataSource, databaseName) = Resolve(target);
        var connectionString = TabularConnectionString.Create(dataSource, s_connectTimeout);

        // The client library has no asynchronous API and cannot cancel a connection attempt, which blocks its
        // thread for as long as the server does not answer. The attempt therefore runs on a thread of its own,
        // and a caller that cancels stops waiting for it.
        var opening = Task.Run(() => Open(connectionString, databaseName), CancellationToken.None);
        try
        {
            return await opening.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _ = DisposeWhenOpenAsync(opening);
            throw;
        }
    }

    private (string DataSource, string DatabaseName) Resolve(TabularSessionTarget target)
    {
        return target switch
        {
            DesktopReportTarget report => (DesktopReportDataSource.Resolve(report, _activatedServers, FindInstances()), report.DatabaseName),
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, "No rule for the kind of target."),
        };
    }

    private ImmutableArray<PowerBIDesktopInstance> FindInstances()
    {
        try
        {
            return _findInstances();
        }
        catch (Win32Exception exception)
        {
            // Without the instances the host cannot tell whether the server of the target is a local engine of
            // Power BI Desktop, so it does not connect.
            throw new BravoException(
                ErrorCode.ModelConnectionFailed, "Windows did not list the processes or the TCP listeners.", exception);
        }
    }

    private static TabularSession Open(string connectionString, string databaseName)
    {
        var server = new Server();
        try
        {
            var database = FindDatabase(server, connectionString, databaseName);

            return new TabularSession(server, database);
        }
        catch
        {
            server.Dispose();
            throw;
        }
    }

    private static Database FindDatabase(Server server, string connectionString, string databaseName)
    {
        Database? database;
        try
        {
            server.Connect(connectionString);
            database = server.Databases.FindByName(databaseName);
        }
        catch (Microsoft.AnalysisServices.AsClientException exception)
        {
            // AsClientException is the base class of the exceptions of the client library. A port that nothing
            // listens on, as after the report was closed, is a ConnectionException with a SocketException inside.
            throw new BravoException(
                ErrorCode.ModelConnectionFailed, "The connection to the Analysis Services engine failed.", exception);
        }

        // The message does not repeat the database name: the web UI shows the message, and the name is a text of
        // the request.
        return database ?? throw new BravoException(
            ErrorCode.ModelDatabaseNotFound, "The Analysis Services engine has no database with the requested name.");
    }

    /// <summary>
    /// Closes the connection of an attempt that its caller no longer waits for, when the attempt ends.
    /// </summary>
    private static async Task DisposeWhenOpenAsync(Task<TabularSession> opening)
    {
        try
        {
            var session = await opening.ConfigureAwait(false);
            session.Dispose();
        }
        catch (BravoException)
        {
            // The attempt failed: there is no connection to close, and nobody to report the failure to.
        }
    }
}
