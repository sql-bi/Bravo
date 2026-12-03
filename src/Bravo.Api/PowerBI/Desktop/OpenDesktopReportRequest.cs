using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Api.PowerBI.Desktop;

/// <summary>
/// A request to open a Power BI Desktop file and wait for its report.
/// </summary>
public sealed record OpenDesktopReportRequest : IValidatableObject
{
    /// <summary>
    /// The full path of the file, such as <c>C:\Reports\Sales.pbix</c>, with the extension <c>.pbix</c> in any
    /// case. The host rejects any other path with a validation error.
    /// </summary>
    public required string Path { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!DesktopFilePath.IsValid(Path))
        {
            var message = "The path is not the full path of a file with the extension .pbix.";
            yield return new ValidationResult(message, [nameof(Path)]);
        }
    }
}
