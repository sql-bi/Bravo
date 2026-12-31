using System.Collections.Generic;
using System.Linq;
using Bravo.Core.AnalysisServices;

namespace Bravo.Host.DataModel;

/// <summary>
/// Represents what the user can read of a model on a server: <paramref name="Model"/>, or only
/// <paramref name="Tables"/> if the user isn't an administrator of the database.
/// </summary>
internal sealed record AnalysisServicesModelContentInfo(ModelInfo? Model, IReadOnlyList<QueryableTableInfo> Tables)
{
    public AnalysisServicesModelContentInfo(AnalysisServicesModelContent content)
        : this(
            content.Model is null ? null : new ModelInfo(content.Model),
            [.. content.Tables.Select(table => new QueryableTableInfo(table))])
    {
    }
}
