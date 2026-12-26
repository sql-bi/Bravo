using Bravo.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Diagnostics;

internal static class ErrorExtensions
{
    private const string TypeBaseAddress = "https://docs.sqlbi.com/bravo/problems/";

    public static ProblemHttpResult ToBadRequest(this Error error)
    {
        var problemDetails = error.ToProblemDetails();
        problemDetails.Status = StatusCodes.Status400BadRequest;

        return TypedResults.Problem(problemDetails);
    }

    /// <summary>
    /// Creates the problem details of an error, including its exception. Return them only to a caller with the API key.
    /// </summary>
    public static ProblemDetails ToProblemDetails(this Error error)
    {
        var problemDetails = new ProblemDetails
        {
            Type = TypeBaseAddress + error.Code,
            Title = error.Message,
            Detail = error.Detail,
        };
        if (error.Exception is not null)
        {
            problemDetails.AddException(error.Exception);
        }

        return problemDetails;
    }
}
