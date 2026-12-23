namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// A running instance of Power BI Desktop. Each one starts its own Analysis Services engine, which holds the model of
/// the open report.
/// </summary>
internal sealed record DesktopInstance(int EnginePort, string WindowTitle)
{
    public string Server => $"localhost:{EnginePort}";
}
