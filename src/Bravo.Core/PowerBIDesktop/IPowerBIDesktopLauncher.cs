using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBIDesktop;

/// <summary>
/// Opens Power BI Desktop files.
/// </summary>
public interface IPowerBIDesktopLauncher
{
    /// <summary>
    /// Opens a Power BI Desktop file with the program that Windows associates with <c>.pbix</c> files, and waits
    /// until Power BI Desktop has loaded the file and shows its report.
    /// </summary>
    /// <param name="path">A path that <see cref="PowerBIDesktopFile.IsValidPath"/> accepts.</param>
    /// <param name="cancellationToken">
    /// A token that stops the wait. Power BI Desktop goes on opening the file.
    /// </param>
    /// <returns>
    /// The report of the file, in any connection mode, or <see langword="null"/> if Power BI Desktop closed before
    /// it showed the report, for example because the user closed it while it loaded the file.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> isn't valid.</exception>
    /// <exception cref="BravoException">
    /// The file couldn't be opened. The error code is <see cref="ErrorCode.DesktopReportOpenFailed"/> if the file
    /// doesn't exist or Windows couldn't start the program that opens it,
    /// <see cref="ErrorCode.DesktopReportsListFailed"/> if the reports couldn't be listed before the file was opened,
    /// or <see cref="ErrorCode.DesktopReportOpenTimedOut"/> if Power BI Desktop didn't show the report within five
    /// minutes.
    /// </exception>
    Task<PowerBIDesktopReport?> OpenFileAsync(string path, CancellationToken cancellationToken);
}
