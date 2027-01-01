using System.Collections.Generic;

namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Represents the templates that the user can choose on the Manage Dates page.
/// </summary>
/// <param name="Items">
/// The template that the report already uses, if any, and then those of Bravo, the organization and the user.
/// </param>
/// <param name="IsComplete">Indicates whether Bravo has read all the custom templates.</param>
/// <param name="OrganizationError">The reason why the organization's folder can't be read, if any.</param>
internal sealed record DateTemplateChoices(
    IReadOnlyList<DateTemplateChoice> Items,
    bool IsComplete,
    Error? OrganizationError);
