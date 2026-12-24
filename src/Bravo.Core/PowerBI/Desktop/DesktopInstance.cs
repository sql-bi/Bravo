using System;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// A running instance of Power BI Desktop. Each one starts its own Analysis Services engine, which holds the model of
/// the open report.
/// </summary>
internal sealed record DesktopInstance(int EngineProcessId, int EnginePort, string WindowTitle)
{
    private const string ServerPrefix = "localhost:";

    /// <summary>
    /// Identifies the instance for as long as it runs. Windows reuses process ids and ports, but a new instance is very
    /// unlikely to get both from the same old one.
    /// </summary>
    public string Id => $"{EngineProcessId}-{EnginePort}";

    public string Server => $"{ServerPrefix}{EnginePort}";

    public DesktopWindowTitle Title => DesktopWindowTitle.Parse(WindowTitle);

    /// <summary>
    /// Determines whether the specified server is a Power BI Desktop engine, even one that is no longer running.
    /// </summary>
    public static bool IsEngineAddress(string server)
    {
        return server.StartsWith(ServerPrefix, StringComparison.Ordinal);
    }

    /// <summary>
    /// Explains why the engine doesn't have exactly one database, the model of the open report.
    /// </summary>
    public Error GetMissingModelError(int databaseCount)
    {
        // When Power BI Desktop starts without a file, it creates a database for a blank report. If the user opens a
        // file instead of using that report, the engine briefly has two databases: the one loading from the file, and
        // the empty one, which is deleted right after.
        var isModelBeingReplaced = databaseCount > 1;

        return isModelBeingReplaced || Title.MayBeLoading
            ? DesktopReportErrors.NotReady
            : DesktopReportErrors.LiveConnection;
    }
}
