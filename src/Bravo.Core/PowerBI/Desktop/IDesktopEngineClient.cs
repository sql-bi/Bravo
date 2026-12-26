using System.Threading;
using System.Threading.Tasks;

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
    /// Determines whether the engine has a model. Returns <see langword="false"/> if the engine doesn't answer in time.
    /// </summary>
    Task<bool> HasModelAsync(DesktopInstance instance, CancellationToken cancellationToken);
}
