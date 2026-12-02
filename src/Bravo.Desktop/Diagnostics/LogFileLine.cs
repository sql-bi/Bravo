using System.Globalization;
using System.Text;
using Bravo.Api.Diagnostics;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// Formats a log record as text for the log file.
/// </summary>
/// <remarks>
/// The first line has the UTC time, the level, the trace ID or <c>-</c>, the category with the event ID in
/// brackets, and the message. The further lines of a multi-line message and the lines of the exception follow,
/// each indented by four spaces, so a line that is not indented starts a record:
/// <code>
/// 2026-11-22T09:30:15.123Z Warning 4bf92f3577b34da6a3ce929d0e0e4736 Bravo.Api.Problems.BravoExceptionHandler[1] The request GET /releases/latest ended with the error UpdateCheckFailed.
///     Bravo.Core.Errors.BravoException: The update feed cannot be read.
/// </code>
/// </remarks>
internal static class LogFileLine
{
    private const string NewLine = "\r\n";
    private const string Indent = "    ";

    // Written in place of the trace ID of a record that has none, so that the first line of every record has the
    // same fields in the same positions.
    private const string NoTrace = "-";

    public static string Format(LogRecord record)
    {
        var line = new StringBuilder();
        line.Append(CultureInfo.InvariantCulture, $"{record.Time.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss.fff'Z'} ");
        line.Append(CultureInfo.InvariantCulture, $"{record.Level} {record.TraceId ?? NoTrace} ");
        line.Append(CultureInfo.InvariantCulture, $"{record.Category}[{record.EventId}] ");
        line.Append(Indented(record.Message));

        if (record.Exception is not null)
        {
            line.Append(NewLine).Append(Indent).Append(Indented(record.Exception));
        }

        return line.ToString();
    }

    private static string Indented(string text)
    {
        return text.ReplaceLineEndings(NewLine + Indent);
    }
}
