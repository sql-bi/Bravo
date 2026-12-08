using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBIService;

/// <summary>
/// Provides the semantic models that a signed-in account can access in the Power BI service.
/// </summary>
public interface ISemanticModelSource
{
    /// <summary>
    /// Reads the semantic models that the account in the specified profile can access, in no particular order.
    /// </summary>
    /// <exception cref="BravoException">
    /// The models couldn't be read. The error code is one of those of
    /// <see cref="IPowerBICredential.GetAccessTokenAsync"/>, <see cref="ErrorCode.ServiceRequestFailed"/> if the
    /// service returned an unexpected response, or a network error code if a request didn't reach the service.
    /// </exception>
    Task<IReadOnlyList<SemanticModel>> GetSemanticModelsAsync(PowerBIProfile profile, CancellationToken cancellationToken);
}
