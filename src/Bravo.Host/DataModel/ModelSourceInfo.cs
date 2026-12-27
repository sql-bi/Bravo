using System.Text.Json.Serialization;
using Bravo.Core.DataModel;

namespace Bravo.Host.DataModel;

/// <summary>
/// Represents the server and the database that a model comes from. The page only keeps it, and sends it back when it
/// asks to format DAX.
/// </summary>
[method: JsonConstructor]
internal sealed record ModelSourceInfo(
    int CompatibilityLevel,
    string? ServerName = null,
    string? ServerVersion = null,
    string? ServerEdition = null,
    string? ServerMode = null,
    string? ServerLocation = null,
    string? DatabaseName = null)
{
    public ModelSourceInfo(ModelSource source)
        : this(
            source.CompatibilityLevel,
            source.ServerName,
            source.ServerVersion,
            source.ServerEdition,
            source.ServerMode,
            source.ServerLocation,
            source.DatabaseName)
    {
    }

    public ModelSource ToModelSource()
    {
        return new ModelSource(
            CompatibilityLevel,
            ServerName,
            ServerVersion,
            ServerEdition,
            ServerMode,
            ServerLocation,
            DatabaseName);
    }
}
