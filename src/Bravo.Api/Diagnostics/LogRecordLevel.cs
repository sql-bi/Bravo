namespace Bravo.Api.Diagnostics;

/// <summary>
/// The severity of a log record, from the least to the most severe.
/// </summary>
public enum LogRecordLevel
{
    Trace,
    Debug,
    Information,
    Warning,
    Error,
    Critical,
}
