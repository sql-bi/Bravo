using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.Options;

namespace Bravo.Api.Logging;

/// <summary>
/// Stores the most recent log records in memory for <c>GET /log</c>. Records are numbered from 1 in the order in
/// which they're appended.
/// </summary>
internal sealed class LogBuffer
{
    private readonly Lock _lock = new();
    private readonly Queue<LogRecord> _records;
    private readonly int _capacity;
    private int _lastNumber;

    public LogBuffer(IOptions<LogBufferOptions> options)
    {
        _capacity = options.Value.Capacity;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_capacity);

        _records = new Queue<LogRecord>(_capacity);
    }

    /// <summary>
    /// Appends the record that <paramref name="createRecord"/> creates for the next record number. If the buffer
    /// is full, the oldest record is discarded.
    /// </summary>
    public void Append(Func<int, LogRecord> createRecord)
    {
        lock (_lock)
        {
            _lastNumber++;
            if (_records.Count == _capacity)
            {
                _records.Dequeue();
            }

            _records.Enqueue(createRecord(_lastNumber));
        }
    }

    /// <summary>
    /// Returns the records whose number is greater than <paramref name="after"/>, which is the number of the last
    /// record the caller has read. Pass 0 to get every record that is still in the buffer.
    /// </summary>
    public LogBatch Read(int after)
    {
        lock (_lock)
        {
            return new LogBatch
            {
                Records = [.. _records.Where(record => record.Number > after)],
                Next = _lastNumber,
            };
        }
    }
}
