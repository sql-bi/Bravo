using System.Collections.Generic;

namespace Bravo.Api.Diagnostics;

/// <summary>
/// The response to a request for the log records that follow a given record number.
/// </summary>
public sealed record LogBatch
{
    /// <summary>
    /// The records with a number greater than the requested one, oldest first. If the number of the first record
    /// is not the requested number plus one, the host no longer holds the records in between.
    /// </summary>
    public required IReadOnlyList<LogRecord> Records { get; init; }

    /// <summary>
    /// The number to pass in the next request: the number of the last record that the host has written.
    /// </summary>
    public required int Next { get; init; }
}
