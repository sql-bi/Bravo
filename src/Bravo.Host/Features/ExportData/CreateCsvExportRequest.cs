using System.Collections.Generic;

namespace Bravo.Host.Features.ExportData;

internal sealed record CreateCsvExportRequest(IReadOnlyList<string> TableNames, CsvOptionsInfo Options);
