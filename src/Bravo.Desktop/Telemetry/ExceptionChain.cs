using System;
using System.Collections.Generic;
using System.Diagnostics;
using Bravo.Desktop.Diagnostics;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// Converts an exception and its inner exceptions to the form that telemetry sends and the crash report stores,
/// with sensitive text redacted and personal names replaced.
/// </summary>
internal static class ExceptionChain
{
    // The limits that the Application Insights SDK applies when it converts an exception itself: 10 exceptions
    // in one telemetry item, and 32,768 characters for the stack frames of each exception.
    internal const int MaxExceptions = 10;

    internal const int MaxStackLength = 32_768;

    /// <summary>
    /// Returns <paramref name="exception"/> followed by its inner exceptions, depth first, at most
    /// <see cref="MaxExceptions"/> in total.
    /// </summary>
    /// <remarks>
    /// In each message, the text inside a sensitive tag is redacted (<see cref="SensitiveTags"/>) and the personal
    /// names are replaced. In each source file path, the personal names are replaced.
    /// </remarks>
    public static IReadOnlyList<ExceptionLink> Create(Exception exception, PersonalNames personalNames)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(personalNames);

        // As in 1.0.x, an AggregateException that wraps a single exception, such as the exception of a faulted
        // task, is replaced by that exception.
        if (exception is AggregateException aggregate)
        {
            exception = aggregate.GetBaseException();
        }

        var links = new List<ExceptionLink>();
        Add(exception, outerId: 0, links, personalNames);

        return [.. links];
    }

    private static void Add(Exception exception, int outerId, List<ExceptionLink> links, PersonalNames personalNames)
    {
        if (links.Count == MaxExceptions)
        {
            return;
        }

        var id = links.Count + 1;
        var (frames, hasFullStack) = GetFrames(exception, personalNames);
        var message = personalNames.RemoveFrom(SensitiveTags.Redact(exception.Message));
        links.Add(new ExceptionLink(id, outerId, exception.GetType().FullName!, message, hasFullStack, frames));

        if (exception is AggregateException aggregate)
        {
            foreach (var aggregated in aggregate.InnerExceptions)
            {
                Add(aggregated, id, links, personalNames);
            }
        }
        else if (exception.InnerException is { } innerException)
        {
            Add(innerException, id, links, personalNames);
        }
    }

    /// <summary>
    /// Returns the stack frames of <paramref name="exception"/>.
    /// </summary>
    /// <remarks>
    /// When the frames exceed <see cref="MaxStackLength"/>, keeps frames from both ends of the stack trace and drops
    /// the middle, as the SDK does: the frames where the exception was thrown, and the frames where the call chain
    /// started.
    /// </remarks>
    private static (IReadOnlyList<ExceptionFrame> Frames, bool HasFullStack) GetFrames(
        Exception exception,
        PersonalNames personalNames)
    {
        var frames = new StackTrace(exception, fNeedFileInfo: true).GetFrames();
        var kept = new List<ExceptionFrame>(frames.Length);
        var length = 0;
        for (var step = 0; step < frames.Length; step++)
        {
            var level = step % 2 == 0 ? frames.Length - 1 - (step / 2) : step / 2;
            var frame = ToFrame(frames[level], level, personalNames);
            length += frame.Length;
            if (length > MaxStackLength)
            {
                return (kept, false);
            }

            kept.Insert(kept.Count / 2, frame);
        }

        return (kept, true);
    }

    private static ExceptionFrame ToFrame(StackFrame frame, int level, PersonalNames personalNames)
    {
        var method = frame.GetMethod();
        var methodName = method is null
            ? "unknown"
            : method.DeclaringType is { } type ? $"{type.FullName}.{method.Name}" : method.Name;
        var assembly = method?.Module.Assembly.FullName ?? "unknown";
        var fileName = frame.GetFileName() is { } path ? personalNames.RemoveFrom(path) : null;

        return new ExceptionFrame(level, methodName, assembly, fileName, frame.GetFileLineNumber());
    }
}
