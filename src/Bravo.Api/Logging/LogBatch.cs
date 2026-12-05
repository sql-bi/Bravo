using System.Collections.Generic;

namespace Bravo.Api.Logging;

/// <summary>
/// The response to a request for the log records that follow a specified record number.
/// </summary>
public sealed record LogBatch
{
    /// <summary>
    /// The records whose number is greater than the requested number, oldest first. If the number of the first
    /// record isn't the requested number plus one, the host no longer has the records in between.
    /// </summary>
    public required IReadOnlyList<LogRecord> Records { get; init; }

    /// <summary>
    /// The number to pass in the next request, which is the number of the last record the host has written.
    /// </summary>
    public required int Next { get; init; }
}
