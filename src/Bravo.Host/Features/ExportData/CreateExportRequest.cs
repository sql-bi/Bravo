using System.Collections.Generic;

namespace Bravo.Host.Features.ExportData;

internal sealed record CreateExportRequest(IReadOnlyList<string> TableNames, CsvOptionsInfo Options);
