using System.Text.Json.Serialization;
using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Host.Features.ManageDates.TemplateEditor;

/// <summary>
/// Represents an open report. The extension sends a report back exactly as it received it. If Visual Studio Code was
/// open while the user upgraded from Bravo 1.x, that report can come from 1.x: the ID is the same, and the extra
/// members are ignored.
/// </summary>
/// <param name="Id">The ID of the Power BI Desktop process.</param>
/// <param name="ReportName">The name to display.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
[method: JsonConstructor]
internal sealed record TemplateEditorReport(int Id, string? ReportName = null)
{
    public TemplateEditorReport(DesktopInstance instance)
        : this(instance.ProcessId, instance.ToReport().Name)
    {
    }
}
