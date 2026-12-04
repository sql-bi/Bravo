using Bravo.Core.PowerBI.Tabular;

namespace Bravo.Core.PowerBI.Service;

// The target carries only the ID, with no server or database name. The session factory looks the model up in the
// list that the Power BI service returned for the signed-in account and builds the connection from that list, so
// no request text ends up in a connection that carries the user's access token.
/// <summary>
/// A Power BI semantic model, identified by its service-assigned ID (<see cref="SemanticModel.Id"/>).
/// </summary>
public sealed record SemanticModelTarget : TabularSessionTarget
{
    public required string SemanticModelId { get; init; }
}
