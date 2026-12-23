using System.Diagnostics;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Host.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Bravo.Host.PowerBI.Desktop;

internal static class DesktopReportProblem
{
    private const string ConnectionFailedType =
        "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/connection-failed";
    private const string LiveConnectionType =
        "https://docs.sqlbi.com/bravo/problems/power-bi/desktop/live-connection";

    public static ProblemDetails Create(DesktopReportException exception)
    {
        var (type, title) = GetProblemType(exception.Error);

        return exception.ToProblemDetails(type, title);
    }

    private static (string Type, string Title) GetProblemType(DesktopReportError error)
    {
        return error switch
        {
            DesktopReportError.ConnectionFailed => (ConnectionFailedType, "Bravo can't connect to the report's model."),
            DesktopReportError.LiveConnection => (LiveConnectionType, "The report has a live connection to its model."),
            _ => throw new UnreachableException(),
        };
    }
}
