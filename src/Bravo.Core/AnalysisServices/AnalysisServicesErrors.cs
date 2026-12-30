using System;

namespace Bravo.Core.AnalysisServices;

/// <summary>
/// Lists the errors that don't depend on where the engine runs.
/// </summary>
internal static class AnalysisServicesErrors
{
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
