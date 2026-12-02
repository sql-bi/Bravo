namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// Whether and how the crash reporter sends the crash as telemetry.
/// </summary>
internal enum CrashReportSubmissionMode
{
    /// <summary>
    /// The build has no telemetry connection string, so it sends no telemetry.
    /// </summary>
    NoTelemetry,

    /// <summary>
    /// The report has format 1, which lacks the telemetry session and the exception chain that a telemetry item
    /// needs.
    /// </summary>
    EarlierFormat,

    /// <summary>
    /// The policies cannot be read.
    /// </summary>
    /// <remarks>
    /// Nothing is sent: the application itself does not start in that state.
    /// </remarks>
    PoliciesUnreadable,

    /// <summary>
    /// A policy disables telemetry.
    /// </summary>
    Forbidden,

    /// <summary>
    /// A policy or the user setting enables telemetry: the reporter sends the crash as soon as its dialog opens.
    /// </summary>
    Automatic,

    /// <summary>
    /// The user setting disables telemetry, or the user settings cannot be read: the reporter sends this one
    /// crash only if the user clicks Send.
    /// </summary>
    OnRequest,
}
