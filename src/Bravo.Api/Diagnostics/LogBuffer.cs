using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Bravo.Api.Diagnostics;

/// <summary>
/// Holds the most recent log records of the host in memory, numbered in the order they were written.
/// </summary>
/// <remarks>
/// The diagnostics pane of the web UI reads them through <c>GET /log</c>.
/// </remarks>
public sealed class LogBuffer
{
    /// <summary>
    /// The default number of records held, meant to exceed what a run normally logs.
    /// </summary>
    public const int DefaultCapacity = 1000;

    private readonly Lock _gate = new();
    private readonly Queue<LogRecord> _records;
    private readonly int _capacity;
    private int _lastNumber;

    public LogBuffer(int capacity = DefaultCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);

        _records = new Queue<LogRecord>(capacity);
        _capacity = capacity;
    }

    /// <summary>
    /// Appends the record that <paramref name="create"/> builds from the next record number, and returns it.
    /// </summary>
    /// <remarks>
    /// When the buffer is full, the oldest record is dropped.
    /// </remarks>
    public LogRecord Append(Func<int, LogRecord> create)
    {
        ArgumentNullException.ThrowIfNull(create);

        lock (_gate)
        {
            _lastNumber++;
            if (_records.Count == _capacity)
            {
                _records.Dequeue();
            }

            var record = create(_lastNumber);
            _records.Enqueue(record);

            return record;
        }
    }

    /// <summary>
    /// Returns the records with a number greater than <paramref name="after"/>, the number of the last record that
    /// the caller has read.
    /// </summary>
    /// <remarks>
    /// Pass 0 to get all the records still held.
    /// </remarks>
    public LogBatch Read(int after)
    {
        lock (_gate)
        {
            return new LogBatch
            {
                Records = [.. _records.Where(record => record.Number > after)],
                Next = _lastNumber,
            };
        }
    }
}
