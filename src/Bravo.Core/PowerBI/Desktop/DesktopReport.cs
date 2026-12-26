namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// Represents a report that is open in Power BI Desktop.
/// </summary>
/// <param name="Id">The ID of the instance that has the report open.</param>
/// <param name="Name">The name to display. It can change while the report is open.</param>
/// <param name="IsLoading">Indicates whether Power BI Desktop is still loading the report.</param>
internal sealed record DesktopReport(string Id, string Name, bool IsLoading);
