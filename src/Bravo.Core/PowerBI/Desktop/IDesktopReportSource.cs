using System.Collections.Generic;

namespace Bravo.Core.PowerBI.Desktop;

public interface IDesktopReportSource
{
    /// <summary>
    /// Lists the reports that are open now in the instances of Power BI Desktop of the Windows session of the
    /// application, one for each instance.
    /// </summary>
    IReadOnlyList<DesktopReport> GetReports();
}
