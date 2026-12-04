using System.Collections.Generic;

namespace Bravo.Api;

public sealed class ApiOptions
{
    /// <summary>
    /// Gets the origins that the API's CORS policy allows. Each origin consists of a scheme, a host, and an
    /// optional port, such as <c>https://bravo.invalid</c>.
    /// </summary>
    /// <remarks>
    /// A browser lets a document read a response only if the document's origin is in this list. If the
    /// list is empty, no document can read a response.
    /// </remarks>
    public IList<string> AllowedOrigins { get; } = [];
}
