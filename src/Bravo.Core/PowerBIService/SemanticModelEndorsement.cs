namespace Bravo.Core.PowerBIService;

// The OpenAPI document doesn't include enum member summaries, so the summary below describes each value.
/// <summary>
/// Specifies the endorsement of a semantic model in the Power BI service. <c>None</c>: the model isn't endorsed.
/// <c>Promoted</c>: its owner promoted it. <c>Certified</c>: the organization certified it.
/// </summary>
public enum SemanticModelEndorsement
{
    // The members start at 1 so that the default value of the enum isn't a valid endorsement.
    None = 1,
    Promoted = 2,
    Certified = 3,
}
