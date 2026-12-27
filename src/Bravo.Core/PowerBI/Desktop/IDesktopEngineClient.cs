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
    /// Extracts the VertiPaq Analyzer model of the open report and its Tabular database, which are what a VPAX file
    /// holds. The model lacks the statistics that come from querying the data.
    /// </summary>
    Task<Result<VpaxTools.VpaxContent>> GetVpaxContentAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken);

    /// <summary>
    /// Extracts the same content as <see cref="GetVpaxContentAsync"/>, including the statistics. This can take minutes
    /// and has no time limit, so let the user cancel it.
    /// </summary>
    Task<Result<VpaxTools.VpaxContent>> GetVpaxContentWithStatisticsAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken);

    /// <summary>
    /// Determines whether the engine has a model. Returns <see langword="false"/> if the engine doesn't answer in time.
    /// </summary>
    Task<bool> HasModelAsync(DesktopInstance instance, CancellationToken cancellationToken);
}
