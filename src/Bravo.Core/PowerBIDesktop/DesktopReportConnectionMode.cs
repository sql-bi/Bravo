namespace Bravo.Core.PowerBIDesktop;

// The OpenAPI document doesn't include enum member summaries, so the summary below describes each value. The web UI
// shows its own message for each member name.
/// <summary>
/// Specifies whether the application can connect to the model of a report that is open in Power BI Desktop, and if
/// not, why. <c>Supported</c>: the report's Analysis Services instance responded and has one database.
/// <c>UnsupportedProcessNotReady</c>: Power BI Desktop has no main window with a title yet, for example while it
/// starts. <c>UnsupportedAnalysisServicesProcessNotFound</c>: Power BI Desktop hasn't started its Analysis Services
/// instance yet. <c>UnsupportedAnalysisServicesConnectionNotFound</c>: the Analysis Services instance doesn't listen
/// for connections yet. <c>UnsupportedAnalysisServicesCompatibilityMode</c>: the Analysis Services instance isn't in
/// Power BI compatibility mode. <c>UnsupportedDatabaseCollectionEmpty</c>: the Analysis Services instance has no
/// database, for example because the report has a live connection to a model on another server.
/// <c>UnsupportedDatabaseCollectionUnexpectedCount</c>: the Analysis Services instance has more than one database.
/// <c>UnsupportedConnectionException</c>: the connection to the Analysis Services instance failed.
/// </summary>
public enum DesktopReportConnectionMode
{
    // The members start at 1 so that the default value of the enum isn't a valid mode.
    Supported = 1,
    UnsupportedProcessNotReady = 2,
    UnsupportedAnalysisServicesProcessNotFound = 3,
    UnsupportedAnalysisServicesConnectionNotFound = 4,
    UnsupportedAnalysisServicesCompatibilityMode = 5,
    UnsupportedDatabaseCollectionEmpty = 6,
    UnsupportedDatabaseCollectionUnexpectedCount = 7,
    UnsupportedConnectionException = 8,
}
