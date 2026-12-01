namespace Bravo.Api.Problems;

/// <summary>
/// The problem codes of the errors that the API itself detects. <c>ProblemCodes.Apply</c> selects the code from
/// the response status. A use case reports an expected error with a member of
/// <see cref="Bravo.Core.Errors.ErrorCode"/> instead. The member names of both enums are the <c>ProblemCode</c>
/// schema of the OpenAPI document, so a new member needs a text in <c>web/model/problem-texts.ts</c>.
/// </summary>
internal enum ApiProblemCode
{
    /// <summary>
    /// Status 400: the request cannot be read, for example a body that cannot be deserialized into the type that
    /// the route expects, a parameter of the wrong type, or a <c>Host</c> header that host filtering rejects.
    /// </summary>
    InvalidRequest,

    /// <summary>
    /// Status 400 from validation: a value of the request is not allowed. The <c>errors</c> member of the problem
    /// details names each invalid value.
    /// </summary>
    ValidationFailed,

    /// <summary>
    /// Status 401: the bearer token is missing or wrong. No route uses status 401 for anything else: a use case
    /// that needs a sign-in to another service reports its absence as an expected error with its own code.
    /// </summary>
    Unauthorized,

    NotFound,

    MethodNotAllowed,

    UnsupportedMediaType,

    /// <summary>
    /// Status 500: an unhandled exception in the host. The response has no detail of the exception.
    /// </summary>
    Unexpected,

    /// <summary>
    /// Any other error status. The status is the only information about the error.
    /// </summary>
    HttpError,
}
