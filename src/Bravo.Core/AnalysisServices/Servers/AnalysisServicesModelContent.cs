using System.Collections.Generic;
using Bravo.Core.DataModel;

namespace Bravo.Core.AnalysisServices.Servers;

/// <summary>
/// Represents what the user can read of a model on a server: its definition, or only its tables.
/// </summary>
/// <param name="Model">The model, or <see langword="null"/> if the user isn't an administrator of the database.</param>
/// <param name="Tables">The tables, if the user can't read the definition of the model.</param>
internal sealed record AnalysisServicesModelContent(Model? Model, IReadOnlyList<TableItem> Tables);
