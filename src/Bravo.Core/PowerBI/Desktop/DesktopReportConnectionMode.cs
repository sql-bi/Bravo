namespace Bravo.Core.PowerBI.Desktop;

// The OpenAPI document has the summary of an enum type but not the summaries of its members, so the summary of the
// type describes each value.
//
// The member names and numbers are the ones of 1.0.x. The web UI has a text for each name, under the key
// errorReportConnection followed by the name (web/model/strings.ts).
/// <summary>
/// Whether the application can connect to the model of a report that is open in Power BI Desktop, and why not.
/// <c>Supported</c>: the local Analysis Services engine of the report answered, and holds one database.
/// <c>UnsupportedProcessNotReady</c>: Power BI Desktop has no main window with a title yet, as while it starts.
/// <c>UnsupportedAnalysisServicesProcessNotFound</c>: Power BI Desktop has not started its Analysis Services
/// engine yet.
/// <c>UnsupportedAnalysisServicesConnectionNotFound</c>: the Analysis Services engine does not listen for
/// connections yet.
/// <c>UnsupportedAnalysisServicesCompatibilityMode</c>: the engine is not in the compatibility mode of Power BI.
/// <c>UnsupportedDatabaseCollectionEmpty</c>: the engine holds no database, as for a report with a live
/// connection, whose model is on another server.
/// <c>UnsupportedDatabaseCollectionUnexpectedCount</c>: the engine holds more than one database.
/// <c>UnsupportedConnectionException</c>: the connection to the engine failed.
/// </summary>
public enum DesktopReportConnectionMode
{
    // The members start at 1, so that default(DesktopReportConnectionMode), the value of an unassigned field, is
    // not a valid mode.

    Supported = 1,

    UnsupportedProcessNotReady = 2,

    UnsupportedAnalysisServicesProcessNotFound = 3,

    UnsupportedAnalysisServicesConnectionNotFound = 4,

    UnsupportedAnalysisServicesCompatibilityMode = 5,

    UnsupportedDatabaseCollectionEmpty = 6,

    UnsupportedDatabaseCollectionUnexpectedCount = 7,

    UnsupportedConnectionException = 8,
}
