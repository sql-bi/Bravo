using System;

namespace Bravo.Core.Telemetry;

/// <summary>
/// Sends unexpected exceptions as telemetry.
/// </summary>
/// <remarks>
/// Call <see cref="Track"/> only for an exception that no code expected, next to the code that logs it. An
/// expected error, such as a <c>BravoException</c>, is not sent: the response or the message that reports it
/// already says what happened.
/// </remarks>
public interface IExceptionTelemetry
{
    /// <summary>
    /// Sends <paramref name="exception"/> if the build has a telemetry endpoint and a policy or the user setting
    /// enables telemetry; otherwise does nothing.
    /// </summary>
    /// <remarks>
    /// Never throws.
    /// </remarks>
    void Track(Exception exception);
}
