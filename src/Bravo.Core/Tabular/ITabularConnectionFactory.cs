using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBIService;

namespace Bravo.Core.Tabular;

// A use case opens a connection for each operation and disposes it when the operation ends. The host keeps no
// connection between two requests, because a connection that stays open holds the model as it was when it opened,
// while the user goes on changing the model in Power BI Desktop.
/// <summary>
/// Opens connections to the Analysis Services instances that hold models.
/// </summary>
public interface ITabularConnectionFactory
{
    /// <summary>
    /// Returns a new, open connection to the specified database on the specified server. The caller disposes the
    /// connection.
    /// </summary>
    /// <remarks>
    /// The host connects only to the Analysis Services instance of a running Power BI Desktop, whose server name has
    /// the form <c>localhost:&lt;port&gt;</c>, and to a server and database that Power BI Desktop specified when it
    /// started the application as an external tool. It connects with the user's Windows identity.
    /// </remarks>
    /// <param name="serverName">The server name, such as <c>localhost:51000</c>.</param>
    /// <param name="databaseName">The database name.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <exception cref="BravoException">
    /// The connection couldn't be opened. The error code is <see cref="ErrorCode.ModelServerNotAllowed"/> if the host
    /// doesn't connect to the server, <see cref="ErrorCode.ModelConnectionFailed"/> if no running Power BI Desktop
    /// has the local server, Windows couldn't list the instances, or the connection failed,
    /// <see cref="ErrorCode.ModelDatabaseNotFound"/> if the server has no such database, or a network error code if a
    /// request to a server over HTTP didn't reach it.
    /// </exception>
    /// <exception cref="OperationCanceledException">The cancellation token was canceled.</exception>
    Task<ITabularConnection> OpenConnectionAsync(string serverName, string databaseName, CancellationToken cancellationToken);

    /// <summary>
    /// Returns a new, open connection to the specified semantic model, which the signed-in account can access. The
    /// caller disposes the connection.
    /// </summary>
    /// <remarks>
    /// The host reads the account's semantic models from the Power BI service and takes every connection value from
    /// the model with the specified ID. It connects to a model through its workspace's XMLA endpoint with
    /// the account's access token, and to a model with a live connection to an on-premises Analysis Services server
    /// with the user's Windows identity.
    /// </remarks>
    /// <param name="semanticModelId">The semantic model ID, which is <see cref="SemanticModel.Id"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <exception cref="BravoException">
    /// The connection couldn't be opened. The error code is <see cref="ErrorCode.SemanticModelNotFound"/> if the
    /// Power BI service doesn't list the model for the account, <see cref="ErrorCode.SemanticModelConnectionNotSupported"/>
    /// if the application can't connect to the model, <see cref="ErrorCode.ModelConnectionFailed"/> if the connection
    /// failed, <see cref="ErrorCode.ModelDatabaseNotFound"/> if the server has no database for the model, an error
    /// code of <see cref="ISemanticModelSource.GetSemanticModelsAsync"/> or
    /// <see cref="IPowerBICredential.GetAccessTokenAsync"/>, such as <see cref="ErrorCode.SignInRequired"/>, or a
    /// network error code if a request didn't reach its server.
    /// </exception>
    /// <exception cref="OperationCanceledException">The cancellation token was canceled.</exception>
    Task<ITabularConnection> OpenSemanticModelConnectionAsync(string semanticModelId, CancellationToken cancellationToken);
}
