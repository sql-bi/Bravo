using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// Gets details for an exception and its inner exceptions in the form that telemetry sends, with personal
/// data redacted.
/// </summary>
internal sealed class ExceptionDetailsProvider(PersonalDataRedactor redactor)
{
    // The Application Insights SDK applies the same limits when it converts an exception itself. It doesn't
    // check the values of an item that is created from exception details.
    internal const int MaxExceptions = 10;

    internal const int MaxStackLength = 32_768;

    internal const int MaxMessageLength = 32_768;

    internal const int MaxNameLength = 1024;

    private readonly PersonalDataRedactor _redactor = redactor;

    /// <summary>
    /// Gets details for the specified exception, followed by its inner exceptions, depth first.
    /// </summary>
    /// <remarks>
    /// The list has at most <see cref="MaxExceptions"/> items. Personal data is redacted from each message and
    /// each source file path. A message is cut to <see cref="MaxMessageLength"/> characters, and a type,
    /// method, assembly, or file name to <see cref="MaxNameLength"/> characters.
    /// </remarks>
    public IReadOnlyList<ExceptionDetails> GetDetails(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        // An AggregateException that wraps a single exception, such as a faulted task's exception, adds
        // nothing, so start with the exception that it wraps.
        if (exception is AggregateException aggregate)
        {
            exception = aggregate.GetBaseException();
        }

        var details = new List<ExceptionDetails>();
        Add(exception, outerId: 0, details);

        return [.. details];
    }

    private void Add(Exception exception, int outerId, List<ExceptionDetails> details)
    {
        if (details.Count == MaxExceptions)
        {
            return;
        }

        var id = details.Count + 1;
        var (stackFrames, hasFullStack) = GetStackFrames(exception);
        // Redact before truncating, so that the cut can't leave a sensitive tag without its end.
        var message = Truncate(_redactor.Redact(exception.Message), MaxMessageLength);
        var typeName = Truncate(exception.GetType().FullName!, MaxNameLength);
        details.Add(new ExceptionDetails(id, outerId, typeName, message, hasFullStack, stackFrames));

        if (exception is AggregateException aggregate)
        {
            foreach (var innerException in aggregate.InnerExceptions)
            {
                Add(innerException, id, details);
            }
        }
        else if (exception.InnerException is { } innerException)
        {
            Add(innerException, id, details);
        }
    }

    // If the frames exceed MaxStackLength, keep frames from both ends of the stack trace and leave out the
    // middle, as the Application Insights SDK does. The first frames show where the exception was thrown, and
    // the last frames show where the call started.
    private (IReadOnlyList<StackFrameInfo> StackFrames, bool HasFullStack) GetStackFrames(Exception exception)
    {
        var frames = new StackTrace(exception, fNeedFileInfo: true).GetFrames();
        var kept = new List<StackFrameInfo>(frames.Length);
        var length = 0;
        for (var i = 0; i < frames.Length; i++)
        {
            // Alternate between the last frames and the first frames, and insert each one in the middle of the
            // list, so that the list stays in stack order.
            var level = i % 2 == 0 ? frames.Length - 1 - (i / 2) : i / 2;
            var frame = CreateStackFrameInfo(frames[level], level);
            length += frame.Length;
            if (length > MaxStackLength)
            {
                return (kept, false);
            }

            kept.Insert(kept.Count / 2, frame);
        }

        return (kept, true);
    }

    private StackFrameInfo CreateStackFrameInfo(StackFrame frame, int level)
    {
        var method = frame.GetMethod();
        var methodName = method is null
            ? "unknown"
            : method.DeclaringType is { } type ? $"{type.FullName}.{method.Name}" : method.Name;
        var assembly = method?.Module.Assembly.FullName ?? "unknown";
        var fileName = frame.GetFileName() is { } path ? Truncate(_redactor.Redact(path), MaxNameLength) : null;

        return new StackFrameInfo(
            level,
            Truncate(methodName, MaxNameLength),
            Truncate(assembly, MaxNameLength),
            fileName,
            frame.GetFileLineNumber());
    }

    private static string Truncate(string value, int maxLength)
    {
        return value.Length > maxLength ? value[..maxLength] : value;
    }
}
