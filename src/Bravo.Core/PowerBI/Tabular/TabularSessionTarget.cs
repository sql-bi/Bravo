namespace Bravo.Core.PowerBI.Tabular;

/// <summary>
/// The model that a tabular session is opened on, as the caller names it.
/// </summary>
public abstract record TabularSessionTarget
{
    // Only this assembly defines a kind of target: an ITabularSessionFactory has a rule for each kind, which says
    // whether the host connects to the server of a target.
    private protected TabularSessionTarget()
    {
    }
}
