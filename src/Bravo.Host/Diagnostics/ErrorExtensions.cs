using Bravo.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Diagnostics;

internal static class ErrorExtensions
{
    private const string TypeBaseAddress = "https://docs.sqlbi.com/bravo/problems/";

    /// <summary>
    /// Creates a 400 response with the problem details of an expected error.
    /// </summary>
    public static ProblemHttpResult ToBadRequest(this Error error)
    {
        var problemDetails = error.ToProblemDetails();
        problemDetails.Status = StatusCodes.Status400BadRequest;

        return TypedResults.Problem(problemDetails);
    }

    /// <summary>
    /// Creates the problem details of an expected error, with its exception for the web UI's diagnostics. Use them only
    /// in an answer to a caller with the API key.
    /// </summary>
    public static ProblemDetails ToProblemDetails(this Error error)
    {
        var problemDetails = new ProblemDetails
        {
            Type = TypeBaseAddress + error.Code,
            Title = error.Message,
        };
        if (error.Exception is not null)
        {
            problemDetails.Detail = error.Exception.Message;
            problemDetails.AddException(error.Exception);
        }

        return problemDetails;
    }
}
