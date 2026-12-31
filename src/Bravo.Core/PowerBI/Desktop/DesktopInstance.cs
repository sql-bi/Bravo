using System;
using System.IO;
using System.Linq;
using Bravo.Core.AnalysisServices;

namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Represents a running instance of Power BI Desktop. Each instance has its own Analysis Services engine, which holds
/// the model of the open report.
/// </summary>
internal sealed record DesktopInstance(int ProcessId, int EngineProcessId, int EnginePort, string WindowTitle)
{
    /// <summary>
    /// Gets a value that identifies the instance while it runs. Windows can reuse the process ID and the port, but a
    /// new instance is very unlikely to get both.
    /// </summary>
    public string Id => $"{EngineProcessId}-{EnginePort}";

    public string Server => $"localhost:{EnginePort}";

    public DesktopWindowTitle Title => DesktopWindowTitle.Parse(WindowTitle);

    /// <summary>
    /// Determines whether an address, such as localhost:50000 or 127.0.0.1:50000, is that of the engine.
    /// </summary>
    public bool HasEngineAddress(string server)
    {
        return Uri.TryCreate($"tcp://{server}", UriKind.Absolute, out var address)
            && address.IsLoopback
            && address.Port == EnginePort;
    }

    public string CreateConnectionString(string applicationName, string? databaseName = null)
    {
        var builder = new AnalysisServicesConnectionStringBuilder
        {
            DataSource = Server,
            InitialCatalog = databaseName,
            ApplicationName = applicationName,
        };

        return builder.ConnectionString;
    }

    /// <summary>
    /// Determines whether the instance has loaded a file. While a file loads, the window title says "Untitled" instead
    /// of the file's name, so a file that is itself called "Untitled" seems loaded too early.
    /// </summary>
    public bool HasLoaded(string path)
    {
        var fileName = Path.GetFileNameWithoutExtension(path);
        // Compare the whole title too, because a file can have a name such as "Training - Power BI Desktop".
        string[] names = [WindowTitle, Title.ReportName, Title.NameWithoutMarker];

        return names.Contains(fileName, StringComparer.OrdinalIgnoreCase);
    }

    public DesktopReport ToReport()
    {
        var title = Title;
        var name = title.ReportName.Length > 0 ? title.ReportName : Server;

        return new DesktopReport(Id, name);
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
