using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBI.Tabular;

// A use case opens a session for each operation and disposes it when the operation ends. The host keeps no
// session between two requests: a connection that stays open holds the metadata of the model as they were when it
// was opened, while the user goes on changing the model in Power BI Desktop, and the host would have to close it
// when the web UI closes its document. The interface is asynchronous although the Analysis Services client
// library is not: an implementation can acquire an access token, or keep a pool of connections, behind it.
public interface ITabularSessionFactory
{
    /// <summary>
    /// Connects to the Analysis Services engine that holds the model of <paramref name="target"/> and returns a
    /// session on its database. The caller disposes the session.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.ModelServerNotAllowed"/>: the host does not connect to the server of the target.
    /// <see cref="ErrorCode.ModelConnectionFailed"/>: the connection failed, or the engine of the target no
    /// longer runs.
    /// <see cref="ErrorCode.ModelDatabaseNotFound"/>: the engine has no database with the name of the target.
    /// For a Power BI semantic model, also:
    /// <see cref="ErrorCode.SignInRequired"/>: no account is signed in, or its access token can't be refreshed
    /// without user interaction.
    /// <see cref="ErrorCode.SemanticModelNotFound"/>: the service doesn't list the model for the account.
    /// <see cref="ErrorCode.SemanticModelConnectionNotSupported"/>: the application can't open a tabular
    /// session on the model.
    /// A <see cref="Network.NetworkFailure"/> error code: a request didn't reach its server.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> was canceled before the session was open.
    /// </exception>
    Task<ITabularSession> OpenAsync(TabularSessionTarget target, CancellationToken cancellationToken);
}
