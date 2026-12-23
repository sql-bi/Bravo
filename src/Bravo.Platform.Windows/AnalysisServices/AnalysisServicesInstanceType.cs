namespace Bravo.Platform.Windows.AnalysisServices;

internal enum AnalysisServicesInstanceType
{
    Unknown,
    PowerBIDesktop,
    PowerBIReportServer,

    /// <summary>
    /// SQL Server Analysis Services, installed as a Windows service.
    /// </summary>
    WindowsService,

    /// <summary>
    /// The integrated workspace of a tabular project that is open in Visual Studio.
    /// </summary>
    VisualStudio,
}
