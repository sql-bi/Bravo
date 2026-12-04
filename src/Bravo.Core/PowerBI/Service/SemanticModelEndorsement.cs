namespace Bravo.Core.PowerBI.Service;

// The type summary describes each value because the OpenAPI document includes an enum's summary but not the
// summaries of its members.
/// <summary>
/// The endorsement of a semantic model in the Power BI service. <c>None</c>: not endorsed. <c>Promoted</c>:
/// promoted by its owner. <c>Certified</c>: certified by the organization.
/// </summary>
public enum SemanticModelEndorsement
{
    // Members start at 1 so that default(SemanticModelEndorsement), the value of an unassigned field, isn't a
    // valid endorsement.
    None = 1,
    Promoted = 2,
    Certified = 3,
}
