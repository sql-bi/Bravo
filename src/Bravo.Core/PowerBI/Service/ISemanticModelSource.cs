using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBI.Service;

// The only place that knows which Power BI API provides the list. An implementation over a different API can
// replace this one without changing any caller.
/// <summary>
/// Reads the signed-in account's semantic models from the Power BI service.
/// </summary>
public interface ISemanticModelSource
{
    /// <summary>
    /// Returns the semantic models that the account in <paramref name="session"/> can access, in no particular
    /// order.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.SignInRequired"/>: the session's access token can't be refreshed without user
    /// interaction.
    /// <see cref="ErrorCode.ServiceRequestFailed"/>: the service returned an unexpected status or body.
    /// A <see cref="Network.NetworkFailure"/> error code: a request didn't reach its server.
    /// </exception>
    Task<IReadOnlyList<SemanticModel>> ListAsync(ServiceSession session, CancellationToken cancellationToken);
}
