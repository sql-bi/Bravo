using System;

namespace Bravo.Core.PowerBI.Desktop;

internal sealed class DesktopReportException : Exception
{
    private DesktopReportException(DesktopReportError error, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
    }

    public DesktopReportError Error { get; }

    public static DesktopReportException LiveConnection(string server)
    {
        return new(DesktopReportError.LiveConnection, $"The Analysis Services engine at {server} has no database.");
    }

    public static DesktopReportException ConnectionFailed(string server, Exception innerException)
    {
        var message = $"The databases of the Analysis Services engine at {server} can't be read.";

        return new(DesktopReportError.ConnectionFailed, message, innerException);
    }
}
