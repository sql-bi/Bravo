using System.Diagnostics;
using Bravo.Core.Policies;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.Policies;

internal static class PolicyProblem
{
    private const string ReadFailedType = "https://docs.sqlbi.com/bravo/problems/policies/read-failed";

    public static ProblemDetails Create(PolicyException exception)
    {
        var (type, title) = GetProblemType(exception.Error);

        return exception.ToProblemDetails(type, title);
    }

    private static (string Type, string Title) GetProblemType(PolicyError error)
    {
        return error switch
        {
            PolicyError.ReadFailed => (ReadFailedType, "The group policies can't be read."),
            _ => throw new UnreachableException(),
        };
    }
}
