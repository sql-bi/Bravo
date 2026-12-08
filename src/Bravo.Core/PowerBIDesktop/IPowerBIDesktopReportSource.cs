using System.Collections.Generic;
using Bravo.Core.Errors;

namespace Bravo.Core.PowerBIDesktop;

/// <summary>
/// Provides the reports that are open in Power BI Desktop on this computer.
/// </summary>
public interface IPowerBIDesktopReportSource
{
    /// <summary>
    /// Gets the report of each running instance of Power BI Desktop in the application's Windows session. The
    /// list is read again at every call.
    /// </summary>
    /// <exception cref="BravoException">
    /// Windows couldn't list the processes or the TCP listeners. The error code is
    /// <see cref="ErrorCode.DesktopReportsListFailed"/>.
    /// </exception>
    IReadOnlyList<PowerBIDesktopReport> GetReports();
}
