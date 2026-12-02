using System.Collections.Generic;

namespace Bravo.Api;

public sealed class ApiOptions
{
    /// <summary>
    /// The origins that the CORS policy of the API allows, each as scheme, host and optional port, such as
    /// <c>https://bravo.invalid</c>.
    /// </summary>
    /// <remarks>
    /// A browser lets a document read a response of the API only if the origin of the document is in this list.
    /// While the list is empty, no document can.
    /// </remarks>
    public IList<string> AllowedOrigins { get; } = [];
}
