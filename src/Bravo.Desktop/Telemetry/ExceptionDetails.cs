using System.Collections.Generic;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// Contains details for a single exception in an exception tree, with personal data redacted.
/// </summary>
/// <param name="Id">The exception's position in the list, starting at 1.</param>
/// <param name="OuterId">
/// The <see cref="Id"/> value for the exception that contains this one, or 0 for the first exception.
/// </param>
/// <param name="TypeName">The full name of the exception type.</param>
/// <param name="Message">The exception message.</param>
/// <param name="HasFullStack">
/// <see langword="false"/> if frames in the middle of the stack trace were left out to stay within
/// <see cref="ExceptionDetailsProvider.MaxStackLength"/>.
/// </param>
/// <param name="StackFrames">The stack frames, starting with the frame where the exception was thrown.</param>
internal sealed record ExceptionDetails(
    int Id,
    int OuterId,
    string TypeName,
    string Message,
    bool HasFullStack,
    IReadOnlyList<StackFrameInfo> StackFrames);
