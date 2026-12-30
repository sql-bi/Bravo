using System;

namespace Bravo.Core.AnalysisServices;

/// <summary>
/// Lists the errors that don't depend on where the engine runs.
/// </summary>
internal static class AnalysisServicesErrors
{
    /// <summary>
    /// Creates the error for a model whose data was refreshed, or whose columns changed, while Bravo was reading it.
    /// </summary>
    /// <param name="tableName">The table that changed, if it's known.</param>
    public static Error DataChanged(string? tableName = null)
    {
        return new("analysis-services/data-changed", "The data changed while Bravo was reading it.")
        {
            Detail = tableName is null ? null : $"Table: {tableName}",
        };
    }

    public static Error QueryFailed(string tableName, Exception exception)
    {
        return new("analysis-services/query-failed", "The data of a table can't be read.", exception)
        {
            Detail = $"Table: {tableName}\n{exception.Message}",
        };
    }

    /// <summary>
    /// Creates the error for a connection that was lost before the engine said whether it had saved the changes.
    /// </summary>
    public static Error UpdateUnconfirmed(Exception exception)
    {
        return new(
            "analysis-services/update-unconfirmed",
            "The engine didn't confirm whether it saved the changes.",
            exception);
    }
}
