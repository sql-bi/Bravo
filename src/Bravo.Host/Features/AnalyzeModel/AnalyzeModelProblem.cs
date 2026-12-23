using System.Diagnostics;
using Bravo.Core.Features.AnalyzeModel;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Features.AnalyzeModel;

internal static class AnalyzeModelProblem
{
    private const string InvalidVpaxFileType = "https://docs.sqlbi.com/bravo/problems/analyze-model/invalid-vpax-file";

    public static ProblemDetails Create(AnalyzeModelException exception)
    {
        var (type, title) = GetProblemType(exception.Error);

        return exception.ToProblemDetails(type, title);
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
