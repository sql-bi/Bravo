using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.Hosting;
using Bravo.Core.Network;
using Bravo.Core.PowerBIService;
using Bravo.Core.Tabular;
using Bravo.Platform.Windows.PowerBIDesktop;
using Microsoft.AnalysisServices.Tabular;
using Microsoft.Identity.Client;
using AccessToken = Microsoft.AnalysisServices.AccessToken;

namespace Bravo.Platform.Windows.Tabular;

// The web UI shows error messages, and server names, database names, and model IDs come from requests, so this class
// puts none of them in a message.
/// <summary>
/// Opens connections to the Analysis Services instances that hold models, with the Analysis Services client library.
/// Every call opens a new connection.
/// </summary>
public sealed class TabularConnectionFactory : ITabularConnectionFactory
{
    private const string LocalServerNamePrefix = "localhost:";

    // The XMLA endpoint first locates the workspace and the model, so it gets more time than an Analysis Services
    // instance on this computer or in the organization.
    private const int ConnectTimeoutSeconds = 15;
    private const int XmlaEndpointConnectTimeoutSeconds = 60;

    // The servers of the Power BI service and Azure Analysis Services. Without an access token, the client library signs
    // in to them with Microsoft Entra ID by itself, in its own window.
    private static readonly ImmutableArray<string> s_cloudServerSchemes =
        ["powerbi://", "pbiazure://", "pbidedicated://", "asazure://", "link://"];

    private readonly ActivatedServers _activatedServers;
    private readonly Func<PowerBIProfile> _getRequiredProfile;
    private readonly ISemanticModelSource _semanticModelSource;
    private readonly Func<IReadOnlyList<PowerBIDesktopInstance>> _getInstances;
    private readonly Action<Server, string> _connect;

    public TabularConnectionFactory(
        ActivatedServers activatedServers,
        PowerBISignInManager signInManager,
        ISemanticModelSource semanticModelSource)
        : this(
            activatedServers,
            signInManager.GetRequiredProfile,
            semanticModelSource,
            PowerBIDesktopInstance.GetInstances,
            static (server, connectionString) => server.Connect(connectionString))
    {
    }

    // Tests pass functions that stand in for the signed-in profile, the running Power BI Desktop instances, and
    // Server.Connect.
    internal TabularConnectionFactory(
        ActivatedServers activatedServers,
        Func<PowerBIProfile> getRequiredProfile,
        ISemanticModelSource semanticModelSource,
        Func<IReadOnlyList<PowerBIDesktopInstance>> getInstances,
        Action<Server, string> connect)
    {
        _activatedServers = activatedServers;
        _getRequiredProfile = getRequiredProfile;
        _semanticModelSource = semanticModelSource;
        _getInstances = getInstances;
        _connect = connect;
    }

    public async Task<ITabularConnection> OpenConnectionAsync(string serverName, string databaseName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serverName);
        ArgumentNullException.ThrowIfNull(databaseName);
        cancellationToken.ThrowIfCancellationRequested();

        var dataSource = GetDataSource(serverName, databaseName);

        return await ConnectAsync(dataSource, databaseId: null, databaseName, credential: null, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ITabularConnection> OpenSemanticModelConnectionAsync(string semanticModelId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(semanticModelId);
        cancellationToken.ThrowIfCancellationRequested();

        // Read the profile once, so that the model, the cluster, and the credential belong to the same sign-in even if
        // another account signs in meanwhile.
        var profile = _getRequiredProfile();
        var models = await _semanticModelSource.GetSemanticModelsAsync(profile, cancellationToken).ConfigureAwait(false);

        var model = models.FirstOrDefault(model => string.Equals(model.Id, semanticModelId, StringComparison.OrdinalIgnoreCase))
            ?? throw new BravoException(
                ErrorCode.SemanticModelNotFound, "The Power BI service doesn't list the semantic model for the signed-in account.");

        switch (model)
        {
            case { Access: SemanticModelAccess.XmlaEndpoint, WorkspaceName: { Length: > 0 } workspaceName }:
                // The workspace on the cluster that serves the account's tenant, which myorg stands for:
                // https://learn.microsoft.com/fabric/enterprise/powerbi/service-premium-connect-tools#connecting-to-a-premium-workspace
                var address = $"powerbi://{profile.ClusterAddress.Host}/v1.0/myorg/{Uri.EscapeDataString(workspaceName)}";

                return await ConnectAsync(address, model.Id, model.Name, profile.Credential, cancellationToken)
                    .ConfigureAwait(false);

            case
            {
                Access: SemanticModelAccess.OnPremisesAnalysisServices,
                OnPremisesServerName: { Length: > 0 } serverName,
                OnPremisesDatabaseName: { Length: > 0 } databaseName,
            } when !IsCloudServer(serverName):
                return await ConnectAsync(serverName, databaseId: null, databaseName, credential: null, cancellationToken)
                    .ConfigureAwait(false);

            default:
                throw new BravoException(ErrorCode.SemanticModelConnectionNotSupported, model.Access switch
                {
                    SemanticModelAccess.AzureAnalysisServices =>
                        "The semantic model has a live connection to Azure Analysis Services, which the application doesn't support.",
                    SemanticModelAccess.OnPremisesAnalysisServices =>
                        "The live connection of the semantic model has no server or database, or its server is in the cloud.",
                    _ => "The workspace of the semantic model has no XMLA endpoint.",
                });
        }
    }

    /// <summary>
    /// Returns the error to report for an exception that was thrown while connecting to the specified data source.
    /// </summary>
    internal static BravoException CreateFailure(Exception exception, string dataSource)
    {
        // The library wraps a failure, and an exception that the token callback throws, in one of its own exceptions.
        var containsMsalException = false;
        foreach (var current in GetSelfAndInnerExceptions(exception))
        {
            switch (current)
            {
                case BravoException failure:
                    // For example, the error that asks the user to sign in again when the access token can't be
                    // refreshed.
                    return failure;

                case HttpRequestException requestException
                    when GetAddress(dataSource) is { } address && NetworkFailure.TryCreate(requestException, address, out var networkFailure):
                    return networkFailure;

                case MsalException:
                    containsMsalException = true;
                    break;
            }
        }

        // An MsalException message can contain the Microsoft Entra ID response, which names the account, so it never
        // reaches the log.
        return new BravoException(
            ErrorCode.ModelConnectionFailed,
            "The connection to the Analysis Services instance failed.",
            containsMsalException ? null : exception);
    }

    // The InnerException property of an AggregateException is only its first inner exception.
    private static IEnumerable<Exception> GetSelfAndInnerExceptions(Exception exception)
    {
        yield return exception;

        IReadOnlyList<Exception> innerExceptions = exception is AggregateException aggregate
            ? aggregate.InnerExceptions
            : exception.InnerException is { } innerException ? [innerException] : [];
        foreach (var inner in innerExceptions)
        {
            foreach (var descendant in GetSelfAndInnerExceptions(inner))
            {
                yield return descendant;
            }
        }
    }

    private static bool IsCloudServer(string serverName)
    {
        var name = serverName.TrimStart();

        return s_cloudServerSchemes.Any(scheme => name.StartsWith(scheme, StringComparison.OrdinalIgnoreCase));
    }

    // Returns the address of a server over HTTP, such as powerbi://host/v1.0/myorg/workspace, or null for a server
    // name such as localhost:51000, which has no host as a URI.
    private static Uri? GetAddress(string dataSource)
    {
        return Uri.TryCreate(dataSource, UriKind.Absolute, out var address) && address.Host.Length > 0 ? address : null;
    }

    private static string CreateConnectionString(string dataSource, string databaseName, bool hasAccessToken)
    {
        // DbConnectionStringBuilder quotes a value that contains a separator, so a server name from a command line
        // stays one value and adds no property. Without a connect timeout, the library waits without limit for an
        // instance that accepts the connection and then doesn't respond. The application name identifies the
        // connection in a trace.
        var builder = new DbConnectionStringBuilder
        {
            { "Data Source", dataSource },
            { "Connect Timeout", (hasAccessToken ? XmlaEndpointConnectTimeoutSeconds : ConnectTimeoutSeconds).ToString(CultureInfo.InvariantCulture) },
            { "Application Name", BravoHostEnvironment.ApplicationName },
        };
        if (hasAccessToken)
        {
            // Only a connection to the XMLA endpoint has an access token, and a workspace has many models.
            builder.Add("Initial Catalog", databaseName);
        }
        else
        {
            // The user's Windows identity, which also keeps the library from showing its own sign-in window:
            // https://learn.microsoft.com/analysis-services/instances/connection-string-properties-analysis-services#authentication-and-security-properties
            builder.Add("Integrated Security", "SSPI");
        }

        return builder.ConnectionString;
    }

    private static AccessToken RefreshAccessToken(IPowerBICredential credential)
    {
        // The library calls back synchronously, on the thread that needs the token. Request threads
        // have no synchronization context, so waiting here can't deadlock. The credential never shows a window: it
        // throws the error that asks the user to sign in again.
        var accessToken = credential.RefreshAccessTokenAsync(CancellationToken.None).GetAwaiter().GetResult();

        return new AccessToken(accessToken.Token, accessToken.ExpiresOn);
    }

    private string GetDataSource(string serverName, string databaseName)
    {
        // The server name comes from a request, and the connection uses the user's Windows identity, so the host
        // connects only to a server that it knows from another source: the Analysis Services instance of a running
        // Power BI Desktop, or a server that Power BI Desktop specified when it started the application.
        var isLocalServerName = serverName.StartsWith(LocalServerNamePrefix, StringComparison.OrdinalIgnoreCase);
        Exception? instancesFailure = null;
        if (isLocalServerName)
        {
            try
            {
                foreach (var instance in _getInstances())
                {
                    // The data source comes from the instance, so nothing from the request reaches the connection
                    // string.
                    if (instance.AnalysisServicesEndPoint is { } endPoint
                        && string.Equals(serverName, PowerBIDesktopInstance.GetServerName(endPoint), StringComparison.OrdinalIgnoreCase))
                    {
                        return PowerBIDesktopInstance.GetDataSource(endPoint);
                    }
                }
            }
            catch (Exception exception) when (exception is Win32Exception or InvalidOperationException { InnerException: Win32Exception })
            {
                // A server that an activation specified doesn't depend on the list.
                instancesFailure = exception;
            }
        }

        if (_activatedServers.Contains(serverName, databaseName) && !IsCloudServer(serverName))
        {
            return serverName;
        }

        if (isLocalServerName)
        {
            // Power BI Desktop ends its Analysis Services instance when the report is closed, so this is a failed
            // connection rather than a refusal. No running Power BI Desktop that the host found listens on the port, so
            // the host doesn't try to connect.
            throw new BravoException(
                ErrorCode.ModelConnectionFailed,
                instancesFailure is null
                    ? "No running Power BI Desktop has an Analysis Services instance with the requested server name. The report might have been closed."
                    : "Windows couldn't list the processes or the TCP listeners, so the Analysis Services instance of Power BI Desktop can't be found.",
                instancesFailure);
        }

        throw new BravoException(
            ErrorCode.ModelServerNotAllowed,
            "The application connects only to the Analysis Services instance of a running Power BI Desktop or to a server "
            + "that Power BI Desktop specified when it started the application, and never to a server in the cloud.");
    }

    private async Task<ITabularConnection> ConnectAsync(
        string dataSource,
        string? databaseId,
        string databaseName,
        IPowerBICredential? credential,
        CancellationToken cancellationToken)
    {
        var server = new Server();
        try
        {
            if (credential is not null)
            {
                // The token is set on the connection, never as the password in the connection string, which the
                // library can't refresh:
                // https://learn.microsoft.com/analysis-services/instances/connection-string-properties-analysis-services#authentication-and-security-properties
                var accessToken = await credential.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
                server.AccessToken = new AccessToken(accessToken.Token, accessToken.ExpiresOn);
                server.OnAccessTokenExpired = _ => RefreshAccessToken(credential);
            }

            // The library has no asynchronous API and can't cancel a connection attempt, which runs on this thread.
            cancellationToken.ThrowIfCancellationRequested();
            _connect(server, CreateConnectionString(dataSource, databaseName, credential is not null));

            // On the XMLA endpoint, a model's database ID is the model ID, which a rename doesn't change.
            var database = (databaseId is null ? null : server.Databases.Find(databaseId))
                ?? server.Databases.FindByName(databaseName)
                ?? throw new BravoException(ErrorCode.ModelDatabaseNotFound, "The Analysis Services instance has no database for the requested model.");

            // A caller that stopped waiting would never dispose the connection.
            cancellationToken.ThrowIfCancellationRequested();

            return new TabularConnection(server, database);
        }
        catch (Exception exception)
        {
            server.Dispose();
            if (exception is BravoException || (exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
            {
                throw;
            }

            // The library doesn't document which exceptions a connection throws.
            throw CreateFailure(exception, dataSource);
        }
    }

    // Disposing the server closes the connection.
    private sealed class TabularConnection(Server server, Database database) : ITabularConnection
    {
        private readonly Server _server = server;

        public Database Database { get; } = database;

        public void Dispose()
        {
            _server.Dispose();
        }
    }
}
