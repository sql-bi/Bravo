using Bravo.Core.PowerBI.Tabular;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Core.Tests.PowerBI.Tabular;

/// <summary>
/// A tabular session on a database that exists only in memory: no Analysis Services engine holds it.
/// </summary>
/// <remarks>
/// A test of a use case reads and changes the Tabular Object Model of the database as it does with a model of an
/// engine. What needs an engine does not work: a query; <see cref="Model.SaveChanges()"/>, which throws; and
/// <see cref="Model.HasLocalChanges"/>, which stays <see langword="false"/> after a change.
/// </remarks>
internal sealed class InMemoryTabularSession(Database database) : ITabularSession
{
    public Database Database { get; } = database;

    /// <param name="json">The database in the JSON of a <c>model.bim</c> file.</param>
    public static InMemoryTabularSession FromJson(string json)
    {
        return new InMemoryTabularSession(JsonSerializer.DeserializeDatabase(json));
    }

    public void Dispose()
    {
    }
}
