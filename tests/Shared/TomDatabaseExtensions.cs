using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Tests.Shared;

internal static class TomDatabaseExtensions
{
    /// <summary>
    /// Creates a copy of the database, including the errors that the engine has reported for the measures. The client
    /// library doesn't copy those.
    /// </summary>
    public static Database CloneWithErrors(this Database database)
    {
        var copy = database.Clone();
        foreach (var measure in database.Model.Tables.SelectMany(table => table.Measures))
        {
            copy.Model.Tables[measure.Table.Name].Measures[measure.Name].SetErrorMessage(measure.ErrorMessage);
        }

        return copy;
    }

    /// <summary>
    /// Creates a copy of the model that tracks its changes, like one that has just been read from an engine. A model
    /// tracks its changes only if it belongs to a server, but the server doesn't have to be connected.
    /// </summary>
    public static Model CreateTrackedModel(this Database database)
    {
        var copy = database.CloneWithErrors();
        new Server().Databases.Add(copy);
        CreateTxManager(copy.Model, isInTransaction: false, isSynced: true);

        return copy.Model;
    }

    /// <summary>
    /// Sets the error that the engine reports for a measure. Only the client library can set this property.
    /// </summary>
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_ErrorMessage")]
    public static extern void SetErrorMessage(this Measure measure, string? value);

    /// <summary>
    /// Makes the model track its changes from its current state. The client library does so when it reads a model.
    /// </summary>
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CreateTxManager")]
    private static extern void CreateTxManager(Model model, bool isInTransaction, bool isSynced);
}
