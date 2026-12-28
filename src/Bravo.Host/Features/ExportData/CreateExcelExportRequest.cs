using System.Collections.Generic;

namespace Bravo.Host.Features.ExportData;

internal sealed record CreateExcelExportRequest(IReadOnlyList<string> TableNames, ExcelOptionsInfo Options);
