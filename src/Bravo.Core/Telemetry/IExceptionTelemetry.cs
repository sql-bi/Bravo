using System;

namespace Bravo.Core.Telemetry;

/// <summary>
/// Sends unexpected exceptions as telemetry. Call <see cref="Track"/> only for an exception that no code
/// expected, next to the code that logs it. An expected error, such as a <c>BravoException</c>, is not sent: the
/// response or the message that reports it already says what happened.
/// </summary>
public interface IExceptionTelemetry
{
    /// <summary>
    /// Sends <paramref name="exception"/> if the build has a telemetry endpoint and a policy or the user setting
    /// enables telemetry; otherwise does nothing. Never throws.
    /// </summary>
    void Track(Exception exception);
}
