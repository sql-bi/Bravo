using System;

namespace Bravo.Core.Features.AnalyzeModel;

internal sealed class AnalyzeModelException : Exception
{
    private AnalyzeModelException(AnalyzeModelError error, string message, Exception? innerException)
        : base(message, innerException)
    {
        Error = error;
    }

    public AnalyzeModelError Error { get; }

    public static AnalyzeModelException InvalidVpaxFile(string message, Exception? innerException = null)
    {
        return new(AnalyzeModelError.InvalidVpaxFile, message, innerException);
    }
}
