namespace Bravo.Core.AnalysisServices;

/// <summary>
/// Represents a model on an Analysis Services server. It isn't a record, because a record's
/// <see cref="object.ToString"/> would print the connection string, which may contain a password.
/// </summary>
internal sealed class AnalysisServicesModel(string id, string name, string connectionString)
{
    public string Id { get; } = id;

    /// <summary>
    /// Gets the name to display, which is that of the report or the semantic model that the user opened.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// Gets the connection string. Never show it.
    /// </summary>
    public string ConnectionString { get; } = connectionString;
}
