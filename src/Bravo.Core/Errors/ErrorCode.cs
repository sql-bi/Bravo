namespace Bravo.Core.Errors;

// The name of a member never changes meaning. A new member needs a text in web/model/problem-texts.ts: the type
// check of the web UI fails until it has one.
/// <summary>
/// The errors that a use case can report with a <see cref="BravoException"/>.
/// </summary>
/// <remarks>
/// The API writes the member name as the <c>code</c> of a problem details response, and the member names are part
/// of the <c>ProblemCode</c> schema of the OpenAPI document.
/// </remarks>
public enum ErrorCode
{
    // The members start at 1, so that default(ErrorCode), the value of an unassigned field, is not a valid code.

    /// <summary>
    /// The update feed could not be downloaded or is not a valid update feed, or the build has no update feed.
    /// </summary>
    /// <remarks>
    /// Whether a newer release exists is unknown.
    /// </remarks>
    UpdateCheckFailed = 1,

    /// <summary>
    /// The user settings could not be saved.
    /// </summary>
    /// <remarks>
    /// The settings in effect are the ones before the change.
    /// </remarks>
    SettingsSaveFailed = 2,

    /// <summary>
    /// The <c>UpdateCheckEnabled</c> policy disables the update check: the host sends no request to the update
    /// feed.
    /// </summary>
    UpdateCheckDisabled = 3,

    /// <summary>
    /// The proxy server responded with status 407: it requires authentication, and it did not accept the
    /// credentials that the host sent, if any.
    /// </summary>
    ProxyAuthenticationRequired = 4,

    /// <summary>
    /// The proxy server responded, and refused to connect to the destination server.
    /// </summary>
    ProxyConnectionRefused = 5,

    /// <summary>
    /// The destination server did not respond: its name could not be resolved, the connection failed, or the
    /// request timed out.
    /// </summary>
    /// <remarks>
    /// An unreachable proxy server is reported with this code too.
    /// </remarks>
    ServerUnreachable = 6,

    /// <summary>
    /// The TLS connection to the destination server could not be established, for example because Windows does
    /// not trust its certificate.
    /// </summary>
    SecureConnectionFailed = 7,

    /// <summary>
    /// The Windows Credential Manager could not save or delete the proxy credentials.
    /// </summary>
    /// <remarks>
    /// The stored credentials, if any, are unchanged.
    /// </remarks>
    ProxyCredentialsStoreFailed = 8,

    /// <summary>
    /// Windows could not list the processes or the TCP listeners of the computer, so the reports that are open in
    /// Power BI Desktop are unknown.
    /// </summary>
    DesktopReportsListFailed = 9,

    /// <summary>
    /// The host does not connect to the Analysis Services server that the request names: it is not a local
    /// engine of Power BI Desktop, and Power BI Desktop did not name it when it started the application as an
    /// external tool.
    /// </summary>
    /// <remarks>
    /// The web UI sends no such request: it asks for the model of a report of the list, or of an activation.
    /// </remarks>
    ModelServerNotAllowed = 10,

    /// <summary>
    /// The connection to the Analysis Services engine that holds a model failed, or no instance of Power BI
    /// Desktop has the local engine that the request names, as after its report was closed.
    /// </summary>
    ModelConnectionFailed = 11,

    /// <summary>
    /// The Analysis Services engine has no database with the name that the request gives.
    /// </summary>
    ModelDatabaseNotFound = 12,

    /// <summary>
    /// Power BI Desktop did not open the file: the file does not exist, or Windows could not start the program that
    /// opens it.
    /// </summary>
    DesktopReportOpenFailed = 13,

    /// <summary>
    /// Power BI Desktop did not show the report of the file within the time that the host waits for it.
    /// </summary>
    /// <remarks>
    /// Power BI Desktop may still be loading the file: once it has, the report is in the list of the reports.
    /// </remarks>
    DesktopReportOpenTimedOut = 14,

    /// <summary>
    /// No account is signed in to the Power BI service, or the signed-in account's access token can't be
    /// refreshed without user interaction.
    /// </summary>
    /// <remarks>
    /// The web UI responds by showing its sign-in dialog. Only the interactive sign-in route shows a sign-in
    /// window.
    /// </remarks>
    SignInRequired = 15,

    /// <summary>
    /// Microsoft Entra ID or the Windows broker rejected the sign-in. Network failures and a sign-in window that
    /// the user closed have their own outcomes.
    /// </summary>
    SignInFailed = 16,

    /// <summary>
    /// The user didn't complete the interactive sign-in before the host's timeout.
    /// </summary>
    SignInTimedOut = 17,

    /// <summary>
    /// A sign-in window is already open, or a sign-in or sign-out is still running.
    /// </summary>
    /// <remarks>
    /// A sign-in window can stay open after its request was aborted. The next request succeeds once the user
    /// finishes signing in or closes that window.
    /// </remarks>
    SignInInProgress = 18,

    /// <summary>
    /// The Power BI service returned an unexpected status, or a body that the host can't read.
    /// </summary>
    ServiceRequestFailed = 19,

    /// <summary>
    /// The Power BI service doesn't list the requested semantic model for the signed-in account.
    /// </summary>
    SemanticModelNotFound = 20,

    /// <summary>
    /// The host can't open a tabular session on the semantic model, because the model has a live connection to
    /// Azure Analysis Services or its workspace has no XMLA endpoint.
    /// </summary>
    SemanticModelConnectionNotSupported = 21,
}
