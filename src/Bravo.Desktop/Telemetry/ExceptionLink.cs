using System.Collections.Generic;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// One exception of an exception chain, in the form that telemetry sends and the crash report stores.
/// </summary>
/// <remarks>
/// Sensitive text is already redacted and personal names are already replaced in its message and in its frames.
/// </remarks>
/// <param name="Id">The 1-based position of the exception in the chain.</param>
/// <param name="OuterId">The <c>Id</c> of the exception that contains this one, or 0 for the first exception.</param>
/// <param name="TypeName">The full name of the exception type.</param>
/// <param name="Message">The exception message.</param>
/// <param name="HasFullStack">
/// <see langword="false"/> when frames in the middle of the stack trace were dropped to stay within
/// <see cref="ExceptionChain.MaxStackLength"/>.
/// </param>
/// <param name="Frames">The stack frames, starting with the frame that threw the exception.</param>
internal sealed record ExceptionLink(
    int Id,
    int OuterId,
    string TypeName,
    string Message,
    bool HasFullStack,
    IReadOnlyList<ExceptionFrame> Frames);
