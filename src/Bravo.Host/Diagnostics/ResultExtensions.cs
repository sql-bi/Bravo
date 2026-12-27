using System;
using Bravo.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Bravo.Host.Diagnostics;

internal static class ResultExtensions
{
    /// <summary>
    /// Creates a 204 response from a successful result, or a 400 response from a failed one.
    /// </summary>
    public static Results<NoContent, ProblemHttpResult> ToHttpResult(this Result result)
    {
        return result.IsSuccess ? TypedResults.NoContent() : result.Error.ToBadRequest();
    }

    /// <summary>
    /// Creates a 200 response from a successful result, or a 400 response from a failed one.
    /// </summary>
    public static Results<Ok<TResponse>, ProblemHttpResult> ToHttpResult<TValue, TResponse>(
        this Result<TValue> result,
        Func<TValue, TResponse> createResponse)
        where TValue : notnull
    {
        return result.IsSuccess ? TypedResults.Ok(createResponse(result.Value)) : result.Error.ToBadRequest();
    }
}
