using System;

namespace Bravo.Core;

/// <summary>
/// A failure that Bravo expects, such as a file that isn't valid. Unexpected failures are exceptions.
/// </summary>
/// <param name="Code">
/// Identifies the error, such as <c>analyze-model/invalid-vpax-file</c>. The page uses it to choose the message that it
/// shows.
/// </param>
/// <param name="Message">What went wrong, in English. It's always the same for a code.</param>
/// <param name="Exception">The exception that caused the error, if any.</param>
internal sealed record Error(string Code, string Message, Exception? Exception = null)
{
    /// <summary>
    /// An explanation specific to this occurrence of the error, if any. The default is the message of the exception.
    /// </summary>
    public string? Detail { get; init; } = Exception?.Message;
}
