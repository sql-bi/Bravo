namespace Bravo.Core.Errors;

// The API uses the member name as the code in a problem details response, and the names are part of the
// ProblemCode schema in the OpenAPI document. The meaning of a name must never change. The web UI selects the
// text it displays by the code, so every new member needs a text there.
/// <summary>
/// Specifies the errors that a use case reports by throwing a <see cref="BravoException"/>.
/// </summary>
public enum ErrorCode
{
    // Members start at 1 so that default(ErrorCode) isn't a valid code.

    /// <summary>
    /// The update feed couldn't be downloaded or isn't valid, or the build has no update feed. It's unknown
    /// whether a newer release exists.
    /// </summary>
    UpdateCheckFailed = 1,

    /// <summary>
    /// The user settings couldn't be saved. The previous settings remain in effect.
    /// </summary>
    SettingsSaveFailed = 2,

    /// <summary>
    /// A policy disables the update check, so the host doesn't contact the update feed.
    /// </summary>
    UpdateCheckDisabled = 3,

    /// <summary>
    /// The proxy server responded with status 407. It requires authentication and didn't accept the credentials
    /// the host sent, if any.
    /// </summary>
    ProxyAuthenticationRequired = 4,

    /// <summary>
    /// The proxy server responded but refused to connect to the destination server.
    /// </summary>
    ProxyConnectionRefused = 5,

    /// <summary>
    /// The destination server didn't respond. Its name couldn't be resolved, the connection failed, or the
    /// request timed out. This code is also used when the proxy server is unreachable.
    /// </summary>
    ServerUnreachable = 6,

    /// <summary>
    /// The TLS connection to the destination server couldn't be established, for example because Windows
    /// doesn't trust its certificate.
    /// </summary>
    SecureConnectionFailed = 7,

    /// <summary>
    /// Windows Credential Manager couldn't save or delete the proxy credentials. Any stored credentials are
    /// unchanged.
    /// </summary>
    ProxyCredentialsStoreFailed = 8,

    /// <summary>
    /// Windows couldn't list the processes or TCP listeners on the computer, so it's unknown which reports are
    /// open in Power BI Desktop.
    /// </summary>
    DesktopReportsListFailed = 9,

    /// <summary>
    /// The host refuses to connect to the Analysis Services instance specified in the request. Either the instance
    /// isn't a local Power BI Desktop instance and Power BI Desktop didn't specify it when it started the
    /// application as an external tool, or it's a server in the Power BI service or Azure Analysis Services, to
    /// which the host never connects with the Windows identity.
    /// </summary>
    ModelServerNotAllowed = 10,

    /// <summary>
    /// The connection to the Analysis Services instance that hosts the model failed. For a local instance specified
    /// in the request, the cause can also be that no running Power BI Desktop has it, for example because the report
    /// was closed, or that Windows couldn't list the running Power BI Desktop instances.
    /// </summary>
    ModelConnectionFailed = 11,

    /// <summary>
    /// The Analysis Services instance has no database for the model specified in the request.
    /// </summary>
    ModelDatabaseNotFound = 12,

    /// <summary>
    /// Power BI Desktop didn't open the file. Either the file doesn't exist, or Windows couldn't start the
    /// program that opens it.
    /// </summary>
    DesktopReportOpenFailed = 13,

    /// <summary>
    /// Power BI Desktop didn't display the report for the file within the time the host waits. Power BI
    /// Desktop might still be loading the file.
    /// </summary>
    DesktopReportOpenTimedOut = 14,

    /// <summary>
    /// No account is signed in to the Power BI service, or the signed-in account's access token can't be
    /// refreshed without user interaction.
    /// </summary>
    SignInRequired = 15,

    /// <summary>
    /// The account has no environment with the requested name, Microsoft Entra ID or the Windows broker rejected
    /// the sign-in, the sign-in library can't use the environment, or the sign-in page couldn't be opened.
    /// </summary>
    SignInFailed = 16,

    /// <summary>
    /// The user didn't complete the interactive sign-in before the host timed out.
    /// </summary>
    SignInTimedOut = 17,

    /// <summary>
    /// A sign-in window is already open, or a sign-in or sign-out is still running.
    /// </summary>
    SignInInProgress = 18,

    /// <summary>
    /// The Power BI service returned an unexpected status or a body that the host can't read, an address of the
    /// service isn't an <c>https</c> address, the <c>PowerBIDiscoveryUrl</c> registry value can't be used, or a
    /// request failed for a reason that has no network error code.
    /// </summary>
    ServiceRequestFailed = 19,

    /// <summary>
    /// The Power BI service doesn't list the requested semantic model for the signed-in account.
    /// </summary>
    SemanticModelNotFound = 20,

    /// <summary>
    /// The host can't connect to the semantic model because the model has a live connection to Azure Analysis
    /// Services, its live connection has no server or database or goes to a server in the cloud, or its workspace
    /// has no XMLA endpoint.
    /// </summary>
    SemanticModelConnectionNotSupported = 21,
}
