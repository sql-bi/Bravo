using System;

namespace Bravo.Api.Logging;

/// <summary>
/// A log record written by the host or by a library that the host uses.
/// </summary>
public sealed record LogRecord
{
    /// <summary>
    /// The sequence number of the record. The host numbers records in the order in which it writes them, starting
    /// at 1 in each process, without gaps.
    /// </summary>
    public required int Number { get; init; }

    /// <summary>
    /// The UTC time at which the host wrote the record.
    /// </summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>
    /// The record's severity level.
    /// </summary>
    public required LogRecordLevel Level { get; init; }

    /// <summary>
    /// The log category, which is usually the full name of the type that wrote the record.
    /// </summary>
    public required string Category { get; init; }

    /// <summary>
    /// The event ID that identifies the log message within its category, or 0 if the message has no event ID.
    /// </summary>
    public required int EventId { get; init; }

    /// <summary>
    /// The event name that identifies the log message within its category. Present only when the message has an
    /// event name.
    /// </summary>
    public string? EventName { get; init; }

    /// <summary>
    /// The log message, in English.
    /// </summary>
    public required string Message { get; init; }

    /// <summary>
    /// The W3C trace ID of the operation that the record belongs to, as 32 hexadecimal digits. Present only when
    /// the record was written during an operation. For a record written while the host handles a request, this
    /// is the trace ID in the <c>traceId</c> member of that request's problem details response, which has the
    /// form <c>00-{trace ID}-{span ID}-{flags}</c>.
    /// </summary>
    public string? TraceId { get; init; }

    /// <summary>
    /// The exception that was logged with the record, as text. The text has the exception type, message, and
    /// stack trace, followed by the same for each inner exception. Present only when the record has an exception.
    /// </summary>
    public string? Exception { get; init; }
}
