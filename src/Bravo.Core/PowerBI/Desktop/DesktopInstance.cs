using System;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Represents a running instance of Power BI Desktop. Each instance has its own Analysis Services engine, which holds
/// the model of the open report.
/// </summary>
internal sealed record DesktopInstance(int EngineProcessId, int EnginePort, string WindowTitle)
{
    private const string ServerPrefix = "localhost:";

    /// <summary>
    /// Gets a value that identifies the instance while it runs. Windows can reuse the process ID and the port, but a
    /// new instance is very unlikely to get both.
    /// </summary>
    public string Id => $"{EngineProcessId}-{EnginePort}";

    public string Server => $"{ServerPrefix}{EnginePort}";

    public DesktopWindowTitle Title => DesktopWindowTitle.Parse(WindowTitle);

    /// <summary>
    /// Determines whether an address belongs to a Power BI Desktop engine, even if that engine is no longer running.
    /// </summary>
    public static bool IsEngineAddress(string server)
    {
        return server.StartsWith(ServerPrefix, StringComparison.Ordinal);
    }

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
