using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Features.AnalyzeModel;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace Bravo.Host.Features.AnalyzeModel;

internal sealed class AnalyzeModelExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    private const string InvalidVpaxFileType = "https://docs.sqlbi.com/bravo/problems/analyze-model/invalid-vpax-file";

    private readonly IProblemDetailsService _problemDetailsService = problemDetailsService;

    public ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not AnalyzeModelException analyzeModelException)
        {
            return ValueTask.FromResult(false);
        }

        var (type, title) = GetProblemType(analyzeModelException.Error);
        httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
        var context = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails =
            {
                Type = type,
                Title = title,
                // When the library found the problem, its own message says what's wrong with the file.
                Detail = (exception.InnerException ?? exception).Message,
            },
            Exception = exception,
        };

        return _problemDetailsService.TryWriteAsync(context);
    }

    private static (string Type, string Title) GetProblemType(AnalyzeModelError error)
    {
        return error switch
        {
            AnalyzeModelError.InvalidVpaxFile => (InvalidVpaxFileType, "The file isn't a valid VPAX file."),
            _ => throw new UnreachableException(),
        };
    }
}
