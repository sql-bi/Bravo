using System;

namespace Bravo.Api.Diagnostics;

/// <summary>
/// A log record of the host, written by the code of the host or by a library that it uses.
/// </summary>
public sealed record LogRecord
{
    /// <summary>
    /// The sequence number of the record. The host numbers its records in the order it writes them, starting at 1
    /// in each process.
    /// </summary>
    public required int Number { get; init; }

    /// <summary>
    /// The time when the host wrote the record, in UTC.
    /// </summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>
    /// The severity of the record.
    /// </summary>
    public required LogRecordLevel Level { get; init; }

    /// <summary>
    /// The log category of the record: usually the full name of the type, in the host or in a library, that wrote
    /// it.
    /// </summary>
    public required string Category { get; init; }

    /// <summary>
    /// The event ID that identifies the log message within its category, or 0 if the message has none.
    /// </summary>
    public required int EventId { get; init; }

    /// <summary>
    /// The event name that identifies the log message within its category, if it has one.
    /// </summary>
    public string? EventName { get; init; }

    /// <summary>
    /// The log message, in English.
    /// </summary>
    public required string Message { get; init; }

    /// <summary>
    /// The W3C trace ID of the operation that the record belongs to, as 32 hexadecimal digits. For a record written
    /// while a request is handled, it is the trace ID inside the <c>traceId</c> of that request's problem details
    /// response, which has the form <c>00-{trace ID}-{span ID}-{flags}</c>.
    /// </summary>
    public string? TraceId { get; init; }

    /// <summary>
    /// The exception attached to the record, as text: its type, its message, its inner exceptions and their stack
    /// traces.
    /// </summary>
    public string? Exception { get; init; }
}
