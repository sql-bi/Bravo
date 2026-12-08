using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Bravo.Core.PowerBIDesktop;

namespace Bravo.Api.PowerBIDesktop;

/// <summary>
/// A request to open a Power BI Desktop file and wait for its report.
/// </summary>
public sealed record OpenDesktopReportRequest : IValidatableObject
{
    /// <summary>
    /// The fully qualified path of the file, such as <c>C:\Reports\Sales.pbix</c>, with the <c>.pbix</c> extension
    /// in any case. Any other path is a validation error.
    /// </summary>
    public required string Path { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!PowerBIDesktopFile.IsValidPath(Path))
        {
            yield return new ValidationResult("The path isn't the fully qualified path of a .pbix file.", [nameof(Path)]);
        }
    }
}
