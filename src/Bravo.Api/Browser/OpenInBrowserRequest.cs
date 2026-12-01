using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Bravo.Core.Browser;

namespace Bravo.Api.Browser;

// Public, like every type that the API sends or receives: validation and the OpenAPI descriptions are generated
// only for public types.
/// <summary>
/// A request to open a web page in the default browser.
/// </summary>
public sealed record OpenInBrowserRequest : IValidatableObject
{
    /// <summary>
    /// The URL of the page: an absolute <c>https</c> or <c>http</c> URL whose host is one of the trusted sites
    /// of the application, or a subdomain of one. The host rejects any other URL with a validation error.
    /// </summary>
    public required Uri Address { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!TrustedSites.Contains(Address))
        {
            var message = "The address is not the one of a page on a site that the application trusts.";
            yield return new ValidationResult(message, [nameof(Address)]);
        }
    }
}
