namespace Bravo.Core.PowerBI.Desktop;

/// <summary>
/// A report that is open in Power BI Desktop.
/// </summary>
/// <param name="Id">The id of the instance that has the report open.</param>
/// <param name="Name">The name to show, which can change while the report is open.</param>
/// <param name="IsLoading">Whether Power BI Desktop is still loading the report.</param>
internal sealed record DesktopReport(string Id, string Name, bool IsLoading);
