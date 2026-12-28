namespace Bravo.Host.Features.ExportData;

/// <summary>
/// Represents the options of an Excel workbook.
/// </summary>
/// <param name="IncludeSummary">Whether to add a sheet that lists the exported tables.</param>
internal sealed record ExcelOptionsInfo(bool IncludeSummary);
