using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Bravo.Core.Browser;

namespace Bravo.Api.Browser;

/// <summary>
/// A request to open a web page in the default browser.
/// </summary>
public sealed record OpenInBrowserRequest : IValidatableObject
{
    /// <summary>
    /// The page URL. It must be an absolute <c>https</c> or <c>http</c> URL whose host is one of the
    /// application's trusted sites or a subdomain of one. Any other URL is a validation error.
    /// </summary>
    public required Uri Address { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!TrustedSites.Contains(Address))
        {
            yield return new ValidationResult("The address isn't a URL on a trusted site.", [nameof(Address)]);
        }
    }
}
