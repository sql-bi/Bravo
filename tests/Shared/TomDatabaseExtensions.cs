using System.Runtime.CompilerServices;
using Microsoft.AnalysisServices.Tabular;

namespace Bravo.Tests.Shared;

internal static class TomDatabaseExtensions
{
    /// <summary>
    /// Creates a copy of the model that tracks its changes, like one that has just been read from an engine. A model
    /// tracks its changes only if it belongs to a server, but the server doesn't have to be connected.
    /// </summary>
    public static Model CreateTrackedModel(this Database database)
    {
        var copy = database.Clone();
        new Server().Databases.Add(copy);
        CreateTxManager(copy.Model, isInTransaction: false, isSynced: true);

        return copy.Model;
    }

    /// <summary>
    /// Makes the model track its changes from its current state. The client library does so when it reads a model.
    /// </summary>
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CreateTxManager")]
    private static extern void CreateTxManager(Model model, bool isInTransaction, bool isSynced);
}
