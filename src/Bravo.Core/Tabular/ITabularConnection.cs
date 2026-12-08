using System;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.Tabular;

/// <summary>
/// Represents an open connection to the Analysis Services instance that holds a model.
/// </summary>
/// <remarks>
/// A connection serves one operation at a time. Disposing it closes the connection, after which
/// <see cref="Database"/> can't be used.
/// </remarks>
public interface ITabularConnection : IDisposable
{
    /// <summary>
    /// Gets the database that holds the model. Its <see cref="Database.Model"/> property is the model in the Tabular
    /// Object Model.
    /// </summary>
    Database Database { get; }
}
