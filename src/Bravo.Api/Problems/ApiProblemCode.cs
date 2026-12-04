namespace Bravo.Api.Problems;

// The member names of this enum and of ErrorCode make up the ProblemCode schema in the OpenAPI document. Every
// new member needs a text in the web UI.
/// <summary>
/// Specifies the problem codes for errors that the API itself detects. <see cref="ProblemCodes.Apply"/> selects
/// the code based on the response status.
/// </summary>
internal enum ApiProblemCode
{
    /// <summary>
    /// Status 400. The request can't be read. For example, the body can't be deserialized, a parameter has the
    /// wrong type, or host filtering rejected the <c>Host</c> header.
    /// </summary>
    InvalidRequest,

    /// <summary>
    /// Status 400 from validation. A value in the request isn't allowed. The <c>errors</c> member of the
    /// problem details identifies each invalid value.
    /// </summary>
    ValidationFailed,

    /// <summary>
    /// Status 401. The bearer token is missing or incorrect. No route uses status 401 for any other purpose.
    /// </summary>
    Unauthorized,

    NotFound,

    MethodNotAllowed,

    UnsupportedMediaType,

    /// <summary>
    /// Status 500. An unhandled exception occurred. The response contains no details about the exception.
    /// </summary>
    Unexpected,

    /// <summary>
    /// Any other error status.
    /// </summary>
    HttpError,
}
