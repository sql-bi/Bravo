using System.Threading;
using System.Threading.Tasks;
using Dax.Vpax.Tools;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Reads from the Analysis Services engines of Power BI Desktop.
/// </summary>
internal interface IDesktopEngineClient
{
    /// <summary>
    /// Extracts the VertiPaq Analyzer model of the open report, which is the same model that a VPAX file holds.
    /// </summary>
    Task<Result<Dax.Metadata.Model>> GetDaxModelAsync(DesktopInstance instance, CancellationToken cancellationToken);

    /// <summary>
    /// Extracts what a VPAX file holds: the VertiPaq Analyzer model, including the statistics that come from querying
    /// the data, and the Tabular database. This can take minutes and has no time limit, so let the user cancel it.
    /// </summary>
    Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether the engine has a model. Returns <see langword="false"/> if the engine doesn't answer in time.
    /// </summary>
    Task<bool> HasModelAsync(DesktopInstance instance, CancellationToken cancellationToken);
}
