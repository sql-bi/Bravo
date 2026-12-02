using System;
using System.Collections.Immutable;
using Bravo.Core.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Api.Problems;

/// <summary>
/// The <c>code</c> extension member of every problem details response: a PascalCase name whose meaning never
/// changes, by which the web UI selects the text that it shows.
/// </summary>
/// <remarks>
/// The codes are a closed set, the <c>ProblemCode</c> schema of the OpenAPI document, and <see cref="Apply"/>
/// ensures that no response has a code outside the set.
/// </remarks>
internal static class ProblemCodes
{
    public const string MemberName = "code";

    /// <summary>
    /// Every code that a response can have: the names of <see cref="ApiProblemCode"/>, then the names of
    /// <see cref="ErrorCode"/>.
    /// </summary>
    public static ImmutableArray<string> All { get; } =
        [.. Enum.GetNames<ApiProblemCode>(), .. Enum.GetNames<ErrorCode>()];

    /// <summary>
    /// Sets the <c>code</c> member of a problem details object, unless it already has a code of
    /// <see cref="All"/>.
    /// </summary>
    /// <remarks>
    /// The code is <c>ValidationFailed</c> for a validation problem, otherwise the code of the response status.
    /// </remarks>
    public static void Apply(ProblemDetailsContext context)
    {
        var problem = context.ProblemDetails;
        if (problem.Extensions.TryGetValue(MemberName, out var code) && code is string name && All.Contains(name))
        {
            return;
        }

        var selected = Select(problem, context.HttpContext.Response.StatusCode);
        problem.Extensions[MemberName] = selected.ToString();
    }

    private static ApiProblemCode Select(ProblemDetails problem, int responseStatus)
    {
        if (problem is HttpValidationProblemDetails)
        {
            return ApiProblemCode.ValidationFailed;
        }

        var status = problem.Status ?? responseStatus;
        return status switch
        {
            StatusCodes.Status400BadRequest => ApiProblemCode.InvalidRequest,
            StatusCodes.Status401Unauthorized => ApiProblemCode.Unauthorized,
            StatusCodes.Status404NotFound => ApiProblemCode.NotFound,
            StatusCodes.Status405MethodNotAllowed => ApiProblemCode.MethodNotAllowed,
            StatusCodes.Status415UnsupportedMediaType => ApiProblemCode.UnsupportedMediaType,
            StatusCodes.Status500InternalServerError => ApiProblemCode.Unexpected,
            _ => ApiProblemCode.HttpError,
        };
    }
}
