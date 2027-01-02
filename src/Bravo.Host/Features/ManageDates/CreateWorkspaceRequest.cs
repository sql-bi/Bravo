namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents a new date template to create.
/// </summary>
/// <param name="Name">The name that the user chose.</param>
/// <param name="BaseTemplateId">The ID of the template to copy, which must be one of Bravo's own.</param>
internal sealed record CreateWorkspaceRequest(string Name, string BaseTemplateId);
