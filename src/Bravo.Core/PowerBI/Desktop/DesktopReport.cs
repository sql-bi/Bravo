namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// A report that is open in Power BI Desktop.
/// </summary>
/// <param name="Name">The name to show, which can change while the report is open.</param>
/// <param name="Server">
/// The Analysis Services engine that holds the model. The server and the database stay the same for as long as the
/// report is open.
/// </param>
/// <param name="Database">The database of the model, or the reason why Bravo can't use the report.</param>
internal sealed record DesktopReport(string Name, string Server, Result<string, DesktopReportException> Database)
{
    /// <summary>
    /// Returns the report of an instance whose engine has these databases, or <see langword="null"/> if it's still
    /// loading.
    /// </summary>
    public static DesktopReport? Create(DesktopInstance instance, Result<string[], DesktopReportException> databases)
    {
        var server = instance.Server;
        var title = DesktopWindowTitle.Parse(instance.WindowTitle);
        var name = title.ReportName.Length > 0 ? title.ReportName : server;

        // Check this before the title, which isn't the report's while another window of Power BI Desktop is in front.
        if (databases.IsSuccess && databases.Value is [var database])
        {
            return new DesktopReport(name, server, database);
        }

        if (title.MayBeLoading)
        {
            return null;
        }

        if (!databases.IsSuccess)
        {
            return new DesktopReport(name, server, databases.Error);
        }

        // For a moment, the engine can hold two databases: the model that is open and the one that replaces it.
        return databases.Value.Length == 0
            ? new DesktopReport(name, server, DesktopReportException.LiveConnection(server))
            : null;
    }
}
