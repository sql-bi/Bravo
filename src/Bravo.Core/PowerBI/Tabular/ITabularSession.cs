using System;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.PowerBI.Tabular;

/// <summary>
/// An open connection to the Analysis Services engine that holds a model.
/// </summary>
/// <remarks>
/// A session serves one operation at a time, and <see cref="IDisposable.Dispose"/> closes the connection.
/// </remarks>
public interface ITabularSession : IDisposable
{
    /// <summary>
    /// The database that holds the model. Its <see cref="Database.Model"/> is the Tabular Object Model of the
    /// model.
    /// </summary>
    Database Database { get; }
}
