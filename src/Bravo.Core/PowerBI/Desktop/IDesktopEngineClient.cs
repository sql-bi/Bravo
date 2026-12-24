using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Reads from the Analysis Services engines that the instances of Power BI Desktop start.
/// </summary>
internal interface IDesktopEngineClient
{
    /// <summary>
    /// Extracts the VertiPaq Analyzer model of the open report, the same model that a VPAX file holds.
    /// </summary>
    Task<Result<Dax.Metadata.Model>> GetDaxModelAsync(DesktopInstance instance, CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether the engine has the model of a report. Returns <see langword="false"/> if the engine doesn't
    /// answer in time.
    /// </summary>
    Task<bool> HasModelAsync(DesktopInstance instance, CancellationToken cancellationToken);
}
