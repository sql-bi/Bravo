using System;
using Bravo.Core.Errors;

namespace Bravo.Core.Telemetry;

/// <summary>
/// Sends telemetry about the application to Application Insights.
/// </summary>
/// <remarks>
/// Telemetry is sent only if the build has a connection string and telemetry is enabled, either by the
/// <c>TelemetryEnabled</c> policy or, if the policy isn't configured, by the user setting.
/// </remarks>
public interface ITelemetryClient
{
    /// <summary>
    /// Sends an exception that the application didn't anticipate. Does nothing if telemetry is disabled.
    /// </summary>
    /// <remarks>
    /// Call this method next to the code that logs the exception. Don't call it for an error that a use case
    /// anticipates, such as a <see cref="BravoException"/>, because the response or the message that reports
    /// the error already says what happened. A failure to send the exception is logged and never thrown.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
    void TrackException(Exception exception);

    /// <summary>
    /// Sends an exception that is ending the process, and waits a few seconds for it to be sent. Does nothing if
    /// telemetry is disabled.
    /// </summary>
    /// <remarks>
    /// Only the handler of unhandled exceptions calls this method, which also works after the host has stopped.
    /// The telemetry item has the custom property <c>ExceptionKind</c> set to <c>Unhandled</c>, which tells a
    /// crash from the other exceptions. A failure to send the exception is logged and never thrown.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
    void TrackUnhandledException(Exception exception);
}
