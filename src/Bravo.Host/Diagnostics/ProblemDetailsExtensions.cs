using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Diagnostics;

internal static class ProblemDetailsExtensions
{
    /// <summary>
    /// Creates a 400 response with the problem details of an expected error.
    /// </summary>
    public static ProblemHttpResult ToBadRequest(this ProblemDetails problemDetails)
    {
        problemDetails.Status = StatusCodes.Status400BadRequest;

        return TypedResults.Problem(problemDetails);
    }
}
