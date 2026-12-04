using System;
using System.Collections.Immutable;
using Bravo.Core.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Api.Problems;

/// <summary>
/// Provides the <c>code</c> extension member that every problem details response includes. A code is a
/// PascalCase name whose meaning never changes, and the web UI uses it to select the text to display.
/// </summary>
internal static class ProblemCodes
{
    public const string MemberName = "code";

    /// <summary>
    /// Gets every code that a response can have: the names of <see cref="ApiProblemCode"/> followed by the names
    /// of <see cref="ErrorCode"/>. These codes make up the <c>ProblemCode</c> schema in the OpenAPI document.
    /// </summary>
    public static ImmutableArray<string> All { get; } =
        [.. Enum.GetNames<ApiProblemCode>(), .. Enum.GetNames<ErrorCode>()];

    /// <summary>
    /// Sets the <c>code</c> member of a problem details object unless it already has a code from
    /// <see cref="All"/>. The code is <c>ValidationFailed</c> for a validation problem. Otherwise, it's the code
    /// that corresponds to the status.
    /// </summary>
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
