using System;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Activation;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;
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
    private readonly ServiceSessionStore _sessions;
    private readonly SemanticModelCatalog _catalog;
    private readonly Func<ImmutableArray<PowerBIDesktopInstance>> _findInstances;

    public TabularSessionFactory(ActivatedServers activatedServers, ServiceSessionStore sessions, SemanticModelCatalog catalog)
        : this(activatedServers, sessions, catalog, PowerBIDesktopInstance.GetInstances)
    {
    }

    // For tests: they pass the instances of Power BI Desktop as data, in place of the ones that are running.
    internal TabularSessionFactory(
        ActivatedServers activatedServers,
        ServiceSessionStore sessions,
        SemanticModelCatalog catalog,
        Func<ImmutableArray<PowerBIDesktopInstance>> findInstances)
    {
        _activatedServers = activatedServers;
        _sessions = sessions;
        _catalog = catalog;
        _findInstances = findInstances;
    }

    public async Task<ITabularSession> OpenAsync(TabularSessionTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();

        var connection = await ResolveAsync(target, cancellationToken).ConfigureAwait(false);

        // Get the token here, while the request can still be canceled. The credential refreshes it silently, or
        // fails with the error that asks the user to sign in again.
        var accessToken = connection.Credential is { } credential
            ? await credential.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false)
            : null;

        // The client library has no asynchronous API and cannot cancel a connection attempt, which blocks its
        // thread for as long as the server does not answer. The attempt therefore runs on a thread of its own,
        // and a caller that cancels stops waiting for it.
        var opening = Task.Run(() => Open(connection, accessToken), CancellationToken.None);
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

    private async Task<TabularConnection> ResolveAsync(TabularSessionTarget target, CancellationToken cancellationToken)
    {
        switch (target)
        {
            case DesktopReportTarget report:
                return new TabularConnection
                {
                    DataSource = DesktopReportDataSource.Resolve(report, _activatedServers, FindInstances),
                    DatabaseName = report.DatabaseName,
                    ConnectTimeout = s_connectTimeout,
                };

            case SemanticModelTarget semanticModel:
                // Read the session once, so that the model, the cluster, and the credential all belong to the
                // same sign-in even if another account signs in meanwhile.
                var session = _sessions.GetRequiredSession();
                var model = await _catalog.GetAsync(session, semanticModel.SemanticModelId, cancellationToken).ConfigureAwait(false);

                return SemanticModelConnection.Create(model, session);

            default:
                throw new ArgumentOutOfRangeException(nameof(target), target, "No rule for the kind of target.");
        }
    }

    private ImmutableArray<PowerBIDesktopInstance> FindInstances()
    {
        try
        {
            return _findInstances();
        }
        catch (Win32Exception exception)
        {
            // Without the instances the host cannot tell whether a local server name is an engine that Power BI
            // Desktop runs now, so it does not connect.
            throw new BravoException(
                ErrorCode.ModelConnectionFailed, "Windows did not list the processes or the TCP listeners.", exception);
        }
    }

    private static TabularSession Open(TabularConnection connection, ServiceAccessToken? accessToken)
    {
        var server = new Server();
        try
        {
            if (accessToken is not null && connection.Credential is { } credential)
            {
                TabularAccessToken.Attach(server, accessToken, credential);
            }

            var database = FindDatabase(server, connection);

            return new TabularSession(server, database);
        }
        catch
        {
            server.Dispose();
            throw;
        }
    }

    private static Database FindDatabase(Server server, TabularConnection connection)
    {
        Database? database;
        try
        {
            server.Connect(TabularConnectionString.Create(connection));

            // On a Power BI XMLA endpoint, a model's database ID is the model ID assigned by the service, which
            // a rename doesn't change. Other engines are searched by database name.
            database = connection.DatabaseId is { } id ? server.Databases.Find(id) : null;
            database ??= server.Databases.FindByName(connection.DatabaseName);
        }
        catch (Microsoft.AnalysisServices.AsClientException exception)
        {
            // AsClientException is the base class of the exceptions of the client library. A port that nothing
            // listens on, as after the report was closed, is a ConnectionException with a SocketException inside.
            throw TabularConnectionFailure.ToBravoException(exception, connection.DataSource);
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
