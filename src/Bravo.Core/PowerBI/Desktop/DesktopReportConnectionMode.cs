namespace Bravo.Core.PowerBI.Desktop;

// The OpenAPI document has the summary of an enum type but not the summaries of its members, so the summary of the
// type describes each value.
//
// The member names are the ones of 1.0.x. The web UI has a text for each of them, under the key
// errorReportConnection followed by the name (web/model/strings.ts).
/// <summary>
/// Whether the application can connect to the model of a report that is open in Power BI Desktop, and why not.
/// <c>Supported</c>: the report has a local Analysis Services engine that listens for connections.
/// <c>UnsupportedProcessNotReady</c>: Power BI Desktop has no main window with a title yet, as while it starts.
/// <c>UnsupportedAnalysisServicesProcessNotFound</c>: Power BI Desktop has not started its Analysis Services
/// engine, or the report has no local model, as with a live connection.
/// <c>UnsupportedAnalysisServicesConnectionNotFound</c>: the Analysis Services engine does not listen for
/// connections yet.
/// </summary>
public enum DesktopReportConnectionMode
{
    // The members start at 1, so that default(DesktopReportConnectionMode), the value of an unassigned field, is
    // not a valid mode.

    Supported = 1,

    UnsupportedProcessNotReady = 2,

    UnsupportedAnalysisServicesProcessNotFound = 3,

    UnsupportedAnalysisServicesConnectionNotFound = 4,
}
