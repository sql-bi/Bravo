using System.Threading;
using System.Threading.Tasks;
using Dax.Vpax.Tools;

namespace Bravo.Core.PowerBI.Service;

/// <summary>
/// Reads the semantic models in the Analysis Services engines of the Power BI service.
/// </summary>
internal interface IServiceEngineClient
{
    /// <summary>
    /// Returns the tables of a semantic model. The user only needs permission to query it.
    /// </summary>
    Task<Result<ServiceTable[]>> GetTablesAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken);

    /// <summary>
    /// Extracts the VertiPaq Analyzer model of a semantic model and its Tabular database, without reading any data. If
    /// the XMLA endpoint doesn't give access to them, returns <see cref="ServiceErrors.XmlaDisabled"/> or
    /// <see cref="ServiceErrors.XmlaRefused"/>.
    /// </summary>
    Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        ServiceSemanticModelDetails model,
        ServiceOperation operation,
        CancellationToken cancellationToken);
}
