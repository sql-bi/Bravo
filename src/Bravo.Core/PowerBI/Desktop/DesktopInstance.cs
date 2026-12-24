namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// A running instance of Power BI Desktop. Each one starts its own Analysis Services engine, which holds the model of
/// the open report.
/// </summary>
internal sealed record DesktopInstance(int EngineProcessId, int EnginePort, string WindowTitle)
{
    /// <summary>
    /// Identifies the instance for as long as it runs. Windows reuses process ids and ports, but a new instance is very
    /// unlikely to get both from the same old one.
    /// </summary>
    public string Id => $"{EngineProcessId}-{EnginePort}";

    public string Server => $"localhost:{EnginePort}";

    public DesktopWindowTitle Title => DesktopWindowTitle.Parse(WindowTitle);

    /// <summary>
    /// Explains why the engine doesn't have exactly one database, the model of the open report.
    /// </summary>
    public Error GetMissingModelError(int databaseCount)
    {
        // For a moment, the engine can hold two databases: the model that is open and the one that replaces it.
        var isModelBeingReplaced = databaseCount > 1;

        return isModelBeingReplaced || Title.MayBeLoading
            ? DesktopReportErrors.NotReady
            : DesktopReportErrors.LiveConnection;
    }
}
