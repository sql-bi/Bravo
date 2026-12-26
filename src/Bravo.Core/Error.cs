using System;

namespace Bravo.Core;

/// <summary>
/// Represents an expected failure, such as a file that isn't valid. Unexpected failures are exceptions.
/// </summary>
/// <param name="Code">The code that identifies the error. The page uses it to choose the message to show.</param>
/// <param name="Message">A description of the error, in English. It's always the same for a given code.</param>
/// <param name="Exception">The exception that caused the error, if any.</param>
internal sealed record Error(string Code, string Message, Exception? Exception = null)
{
    /// <summary>
    /// Gets the explanation of this occurrence of the error. By default, it's the exception's message.
    /// </summary>
    public string? Detail { get; init; } = Exception?.Message;
}
