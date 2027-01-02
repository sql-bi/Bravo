using System.Collections.Generic;
using System.Linq;
using Dax.Template.Model;

namespace Bravo.Host.Features.ManageDates.TemplateEditor;

/// <summary>
/// Represents the tables that a template creates or changes.
/// </summary>
internal sealed record TemplateEditorPreview(IReadOnlyList<TemplateEditorTable> ModifiedObjects)
{
    public TemplateEditorPreview(ModelChanges changes)
        : this([.. changes.ModifiedObjects.Select(table => new TemplateEditorTable(table))])
    {
    }
}
