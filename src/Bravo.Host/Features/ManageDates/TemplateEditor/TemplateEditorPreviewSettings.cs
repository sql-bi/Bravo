namespace Bravo.Host.Features.ManageDates.TemplateEditor;

/// <param name="CustomPackagePath">The path of the package that the extension has built.</param>
/// <param name="PreviewRows">
/// The number of sample rows for each table, which the user can change in the extension's settings.
/// </param>
internal sealed record TemplateEditorPreviewSettings(string CustomPackagePath, int PreviewRows);
